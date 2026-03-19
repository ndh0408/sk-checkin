using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Auth;
using SKCheckin.Application.Features.Auth.DTOs;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Interfaces;
using SKCheckin.Infrastructure.Security;

namespace SKCheckin.Infrastructure.Services;

public class AuthService : IAuthService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly JwtSettings _jwtSettings;
    private readonly ILogger<AuthService> _logger;

    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public AuthService(IUnitOfWork unitOfWork, IOptions<JwtSettings> jwtSettings, ILogger<AuthService> logger)
    {
        _unitOfWork = unitOfWork;
        _jwtSettings = jwtSettings.Value;
        _logger = logger;
    }

    public async Task<Result<LoginResponse>> LoginAsync(LoginRequest request, string? ipAddress = null)
    {
        var user = await _unitOfWork.Users.Query()
            .FirstOrDefaultAsync(u => u.Username == request.Username && u.IsActive);

        if (user == null)
        {
            // Timing attack mitigation: always run BCrypt even when user not found
            BCrypt.Net.BCrypt.HashPassword(request.Password);
            _logger.LogWarning("Failed login attempt for unknown user {Username} from {Ip}", request.Username, ipAddress);
            return Result<LoginResponse>.Fail("Invalid username or password.");
        }

        // Check lockout
        if (user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTime.UtcNow)
        {
            var remaining = (int)(user.LockoutEnd.Value - DateTime.UtcNow).TotalMinutes + 1;
            _logger.LogWarning("Locked out login attempt for {Username} from {Ip}", request.Username, ipAddress);
            return Result<LoginResponse>.Fail($"Account is locked. Try again in {remaining} minutes.");
        }

        if (!BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            user.FailedLoginCount++;
            if (user.FailedLoginCount >= MaxFailedAttempts)
            {
                user.LockoutEnd = DateTime.UtcNow.Add(LockoutDuration);
                _logger.LogWarning("Account {Username} locked after {Count} failed attempts from {Ip}",
                    request.Username, user.FailedLoginCount, ipAddress);
            }
            await _unitOfWork.Users.UpdateAsync(user);
            await _unitOfWork.SaveChangesAsync();

            _logger.LogWarning("Failed login attempt ({Count}/{Max}) for {Username} from {Ip}",
                user.FailedLoginCount, MaxFailedAttempts, request.Username, ipAddress);
            return Result<LoginResponse>.Fail("Invalid username or password.");
        }

        // Reset lockout on successful login
        user.FailedLoginCount = 0;
        user.LockoutEnd = null;

        var token = GenerateJwtToken(user);
        var refreshToken = GenerateRefreshToken();

        user.RefreshToken = HashToken(refreshToken);
        user.RefreshTokenExpiry = DateTime.UtcNow.AddDays(7);
        user.LastLoginAt = DateTime.UtcNow;
        user.LastLoginIp = ipAddress;

        await _unitOfWork.Users.UpdateAsync(user);
        await _unitOfWork.SaveChangesAsync();

        await _unitOfWork.AuditLogs.LogAsync(new AuditLog
        {
            UserId = user.Id, UserName = user.Username,
            Action = "Login", EntityType = "User", EntityId = user.Id.ToString(),
            IpAddress = ipAddress
        });
        await _unitOfWork.SaveChangesAsync();

        _logger.LogInformation("User {Username} logged in from {Ip}", user.Username, ipAddress);

        return Result<LoginResponse>.Ok(new LoginResponse(
            token, refreshToken,
            new UserDto(user.Id, user.Username, user.Email, user.FullName, user.Role, user.IsActive, user.LastLoginAt)
        ));
    }

    public async Task<Result> LogoutAsync(Guid userId)
    {
        var user = await _unitOfWork.Users.GetByIdAsync(userId);
        if (user == null) return Result.Fail("User not found.");

        user.RefreshToken = null;
        user.RefreshTokenExpiry = null;
        await _unitOfWork.Users.UpdateAsync(user);
        await _unitOfWork.SaveChangesAsync();

        return Result.Ok("Logged out successfully.");
    }

    public async Task<Result> ChangePasswordAsync(Guid userId, ChangePasswordRequest request)
    {
        var user = await _unitOfWork.Users.GetByIdAsync(userId);
        if (user == null) return Result.Fail("User not found.");

        if (!BCrypt.Net.BCrypt.Verify(request.CurrentPassword, user.PasswordHash))
            return Result.Fail("Current password is incorrect.");

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
        await _unitOfWork.Users.UpdateAsync(user);
        await _unitOfWork.SaveChangesAsync();

        return Result.Ok("Password changed successfully.");
    }

    public async Task<Result<LoginResponse>> RefreshTokenAsync(string refreshToken)
    {
        var hashedToken = HashToken(refreshToken);
        var user = await _unitOfWork.Users.Query()
            .FirstOrDefaultAsync(u => u.RefreshToken == hashedToken && u.RefreshTokenExpiry > DateTime.UtcNow);

        if (user == null) return Result<LoginResponse>.Fail("Invalid or expired refresh token.");

        var token = GenerateJwtToken(user);
        var newRefreshToken = GenerateRefreshToken();

        user.RefreshToken = HashToken(newRefreshToken);
        user.RefreshTokenExpiry = DateTime.UtcNow.AddDays(7);
        await _unitOfWork.Users.UpdateAsync(user);
        await _unitOfWork.SaveChangesAsync();

        return Result<LoginResponse>.Ok(new LoginResponse(
            token, newRefreshToken,
            new UserDto(user.Id, user.Username, user.Email, user.FullName, user.Role, user.IsActive, user.LastLoginAt)
        ));
    }

    private string GenerateJwtToken(User user)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtSettings.Secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Username),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.GivenName, user.FullName),
            new Claim(ClaimTypes.Role, user.Role.ToString()),
            new Claim("role_id", ((int)user.Role).ToString())
        };

        var token = new JwtSecurityToken(
            issuer: _jwtSettings.Issuer,
            audience: _jwtSettings.Audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(_jwtSettings.ExpiryMinutes),
            signingCredentials: credentials
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string GenerateRefreshToken()
    {
        var randomBytes = new byte[64];
        using var rng = RandomNumberGenerator.Create();
        rng.GetBytes(randomBytes);
        return Convert.ToBase64String(randomBytes);
    }

    private static string HashToken(string token)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToBase64String(bytes);
    }
}
