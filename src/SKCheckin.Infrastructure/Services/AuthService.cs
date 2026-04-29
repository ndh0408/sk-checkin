using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SKCheckin.Application.Common;
using static SKCheckin.Application.Common.BusinessRules;
using static SKCheckin.Application.Common.Msg;
using SKCheckin.Application.Features.Auth;
using SKCheckin.Application.Features.Auth.DTOs;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Interfaces;
using SKCheckin.Infrastructure.Data;
using SKCheckin.Infrastructure.Security;

namespace SKCheckin.Infrastructure.Services;

public class AuthService : IAuthService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly AppDbContext _db;
    private readonly JwtSettings _jwtSettings;
    private readonly ILogger<AuthService> _logger;

    private const int MaxFailedAttempts = Application.Common.BusinessRules.MaxFailedLoginAttempts;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(Application.Common.BusinessRules.LockoutMinutes);

    /// <summary>
    /// Pre-computed BCrypt hash used to absorb timing on the unknown-user path so it
    /// runs roughly the same total CPU as the known-user wrong-password path. Verified
    /// once at static init; the value is a hash of "no-such-user-placeholder" with cost 11.
    /// </summary>
    private static readonly string DummyBCryptHash = BCrypt.Net.BCrypt.HashPassword("no-such-user-placeholder");

    public const string SecurityStampClaimType = "sks";

    public AuthService(IUnitOfWork unitOfWork, AppDbContext db, IOptions<JwtSettings> jwtSettings, ILogger<AuthService> logger)
    {
        _unitOfWork = unitOfWork;
        _db = db;
        _jwtSettings = jwtSettings.Value;
        _logger = logger;
    }

    public async Task<Result<LoginResponse>> LoginAsync(LoginRequest request, string? ipAddress = null)
    {
        // Constant-time scaffolding: every code path performs (BCrypt.Verify against some
        // hash) + (one DB write to a single user row or a no-op), then returns. This
        // closes the user-enumeration timing oracle (~5 ms unknown vs ~150 ms known).
        var user = await _unitOfWork.Users.Query()
            .FirstOrDefaultAsync(u => (u.Username == request.Username || u.Email == request.Username) && u.IsActive);

        if (user == null)
        {
            // Burn the same CPU as a real verify to flatten timing.
            BCrypt.Net.BCrypt.Verify(request.Password, DummyBCryptHash);
            // Audit-log failed login for an unknown user — without this the audit table
            // cannot show probe activity from the SECRETS.md incident-response runbook.
            await _unitOfWork.AuditLogs.LogAsync(new AuditLog
            {
                UserName = request.Username,
                Action = "LoginFailed",
                EntityType = "User",
                EntityId = "(unknown)",
                Detail = "Unknown username or email",
                IpAddress = ipAddress
            });
            await _unitOfWork.SaveChangesAsync();
            _logger.LogWarning("Failed login attempt for unknown user {Username} from {Ip}", request.Username, ipAddress);
            return Result<LoginResponse>.Fail(Application.Common.Msg.InvalidCredentials);
        }

        // Lockout check first; reveal lockout via uniform message + audit row.
        if (user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTime.UtcNow)
        {
            // Burn equivalent CPU.
            BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash ?? DummyBCryptHash);
            await _unitOfWork.AuditLogs.LogAsync(new AuditLog
            {
                UserId = user.Id,
                UserName = user.Username,
                Action = "LoginFailed",
                EntityType = "User",
                EntityId = user.Id.ToString(),
                Detail = "Account locked",
                IpAddress = ipAddress
            });
            await _unitOfWork.SaveChangesAsync();
            _logger.LogWarning("Locked out login attempt for {Username} from {Ip}", request.Username, ipAddress);
            return Result<LoginResponse>.Fail(Application.Common.Msg.InvalidCredentials);
        }

        if (!user.IsPasswordSet || string.IsNullOrEmpty(user.PasswordHash))
        {
            // Run a verify against the dummy so the not-activated branch matches timing
            // of the wrong-password branch. Return uniform message — do NOT leak that
            // the account exists but is awaiting password set.
            BCrypt.Net.BCrypt.Verify(request.Password, DummyBCryptHash);
            await _unitOfWork.AuditLogs.LogAsync(new AuditLog
            {
                UserId = user.Id,
                UserName = user.Username,
                Action = "LoginFailed",
                EntityType = "User",
                EntityId = user.Id.ToString(),
                Detail = "Account not activated",
                IpAddress = ipAddress
            });
            await _unitOfWork.SaveChangesAsync();
            return Result<LoginResponse>.Fail(Application.Common.Msg.InvalidCredentials);
        }

        if (!BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            // Single atomic SQL — increment FailedLoginCount and conditionally set LockoutEnd.
            // No read-modify-write race: two concurrent wrong-password attempts both apply
            // their increment, and the higher one triggers the lockout.
            var lockoutEnd = DateTime.UtcNow.Add(LockoutDuration);
            var newCount = await _unitOfWork.Users.ReadOnlyQuery()
                .Where(u => u.Id == user.Id)
                .Select(u => u.FailedLoginCount + 1)
                .FirstOrDefaultAsync();

            await _db.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE ""Users""
                   SET ""FailedLoginCount"" = ""FailedLoginCount"" + 1,
                       ""LockoutEnd"" = CASE
                          WHEN ""FailedLoginCount"" + 1 >= {MaxFailedAttempts} THEN {lockoutEnd}
                          ELSE ""LockoutEnd""
                       END
                 WHERE ""Id"" = {user.Id}");

            await _unitOfWork.AuditLogs.LogAsync(new AuditLog
            {
                UserId = user.Id,
                UserName = user.Username,
                Action = newCount >= MaxFailedAttempts ? "AccountLocked" : "LoginFailed",
                EntityType = "User",
                EntityId = user.Id.ToString(),
                Detail = newCount >= MaxFailedAttempts
                    ? $"Locked after {newCount} failed attempts"
                    : $"Failed login attempt ({newCount}/{MaxFailedAttempts})",
                IpAddress = ipAddress
            });
            await _unitOfWork.SaveChangesAsync();

            if (newCount >= MaxFailedAttempts)
                _logger.LogWarning("Account {Username} locked after {Count} failed attempts from {Ip}",
                    request.Username, newCount, ipAddress);
            _logger.LogWarning("Failed login attempt ({Count}/{Max}) for {Username} from {Ip}",
                newCount, MaxFailedAttempts, request.Username, ipAddress);
            return Result<LoginResponse>.Fail(Application.Common.Msg.InvalidCredentials);
        }

        // Reset lockout on successful login
        user.FailedLoginCount = 0;
        user.LockoutEnd = null;

        var token = GenerateJwtToken(user);
        var refreshToken = GenerateRefreshToken();

        user.RefreshToken = HashToken(refreshToken);
        user.RefreshTokenExpiry = DateTime.UtcNow.AddDays(BusinessRules.RefreshTokenDays);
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
            new UserDto(user.Id, user.Username, user.Email, user.FullName, user.Role, user.IsActive, user.LastLoginAt),
            user.SecurityStamp
        ));
    }

    public async Task<Result> LogoutAsync(Guid userId)
    {
        var user = await _unitOfWork.Users.GetByIdAsync(userId);
        if (user == null) return Result.Fail(Msg.UserNotFound);

        // Bump the security stamp so any other already-issued cookies are invalidated
        // on their next OnValidatePrincipal pass. Also wipe the refresh token.
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.RefreshToken = null;
        user.RefreshTokenExpiry = null;
        await _unitOfWork.Users.UpdateAsync(user);

        await _unitOfWork.AuditLogs.LogAsync(new AuditLog
        {
            UserId = user.Id,
            UserName = user.Username,
            Action = "Logout",
            EntityType = "User",
            EntityId = user.Id.ToString()
        });
        await _unitOfWork.SaveChangesAsync();

        return Result.Ok("Đăng xuất thành công.");
    }

    public async Task<Result> ChangePasswordAsync(Guid userId, ChangePasswordRequest request)
    {
        var user = await _unitOfWork.Users.GetByIdAsync(userId);
        if (user == null) return Result.Fail(Msg.UserNotFound);

        if (!BCrypt.Net.BCrypt.Verify(request.CurrentPassword, user.PasswordHash))
            return Result.Fail("Mật khẩu hiện tại không đúng.");

        var (valid, error) = Application.Common.PasswordPolicy.Validate(request.NewPassword);
        if (!valid) return Result.Fail(error!);

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
        // Rotate stamp + clear refresh token so any existing sessions on other devices
        // are kicked. Industry standard "change password ⇒ all sessions logout".
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.RefreshToken = null;
        user.RefreshTokenExpiry = null;
        await _unitOfWork.Users.UpdateAsync(user);

        await _unitOfWork.AuditLogs.LogAsync(new AuditLog
        {
            UserId = user.Id,
            UserName = user.Username,
            Action = "ChangePassword",
            EntityType = "User",
            EntityId = user.Id.ToString()
        });
        await _unitOfWork.SaveChangesAsync();

        return Result.Ok("Đổi mật khẩu thành công.");
    }

    public async Task<Result<LoginResponse>> RefreshTokenAsync(string refreshToken)
    {
        var hashedToken = HashToken(refreshToken);

        // Atomically find and invalidate old token to prevent race conditions
        var user = await _unitOfWork.Users.Query()
            .FirstOrDefaultAsync(u => u.RefreshToken == hashedToken && u.RefreshTokenExpiry > DateTime.UtcNow);

        if (user == null) return Result<LoginResponse>.Fail("Token làm mới không hợp lệ hoặc đã hết hạn.");

        var token = GenerateJwtToken(user);
        var newRefreshToken = GenerateRefreshToken();

        // Immediately rotate — concurrent request with same old token will fail
        // because FirstOrDefaultAsync above won't find the old hash anymore after save
        user.RefreshToken = HashToken(newRefreshToken);
        user.RefreshTokenExpiry = DateTime.UtcNow.AddDays(BusinessRules.RefreshTokenDays);
        await _unitOfWork.Users.UpdateAsync(user);

        try
        {
            await _unitOfWork.SaveChangesAsync();
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
        {
            return Result<LoginResponse>.Fail("Token đã được sử dụng. Vui lòng đăng nhập lại.");
        }

        return Result<LoginResponse>.Ok(new LoginResponse(
            token, newRefreshToken,
            new UserDto(user.Id, user.Username, user.Email, user.FullName, user.Role, user.IsActive, user.LastLoginAt),
            user.SecurityStamp
        ));
    }

    public async Task<Result<string>> ForgotPasswordAsync(string email)
    {
        var user = await _unitOfWork.Users.Query()
            .FirstOrDefaultAsync(u => u.Email == email && u.IsActive && !u.IsDeleted);

        if (user == null)
        {
            // Don't reveal whether email exists — always return success
            return Result<string>.Ok(null!, "Nếu email tồn tại, bạn sẽ nhận được link đặt lại mật khẩu.");
        }

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        user.ResetPasswordToken = HashToken(token);
        user.ResetPasswordExpiry = DateTime.UtcNow.AddHours(BusinessRules.ResetTokenHours);

        await _unitOfWork.Users.UpdateAsync(user);
        await _unitOfWork.AuditLogs.LogAsync(new AuditLog
        {
            UserId = user.Id,
            UserName = user.Username,
            Action = "PasswordResetRequested",
            EntityType = "User",
            EntityId = user.Id.ToString()
        });
        await _unitOfWork.SaveChangesAsync();

        _logger.LogInformation("Password reset requested for {Email}", email);
        return Result<string>.Ok(token, "Nếu email tồn tại, bạn sẽ nhận được link đặt lại mật khẩu.");
    }

    public async Task<Result> ResetPasswordAsync(ResetPasswordRequest request)
    {
        if (request.Password != request.ConfirmPassword)
            return Result.Fail("Mật khẩu xác nhận không khớp.");

        var (valid, error) = Application.Common.PasswordPolicy.Validate(request.Password);
        if (!valid) return Result.Fail(error!);

        var hashedToken = HashToken(request.Token);
        string? emailForLog = null;
        Guid? auditUserId = null;
        string? auditUserName = null;
        var failure = (string?)null;

        // Single atomic transaction with retry — password change and token invalidation
        // commit together, so a crash between the two cannot leave the token reusable.
        await _unitOfWork.ExecuteInTransactionWithRetryAsync(async () =>
        {
            var user = await _unitOfWork.Users.Query()
                .FirstOrDefaultAsync(u => u.ResetPasswordToken == hashedToken && !u.IsDeleted);

            if (user == null) { failure = Msg.InvalidOrExpiredLink; return; }
            if (!user.ResetPasswordExpiry.HasValue || user.ResetPasswordExpiry.Value < DateTime.UtcNow)
            {
                failure = "Liên kết đã hết hạn. Vui lòng yêu cầu lại.";
                return;
            }

            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);
            user.IsPasswordSet = true;
            user.ResetPasswordToken = null;
            user.ResetPasswordExpiry = null;
            user.FailedLoginCount = 0;
            user.LockoutEnd = null;
            // Reset rotates the stamp + clears the refresh token, kicking any session
            // an attacker may already hold from an unrelated capture.
            user.SecurityStamp = Guid.NewGuid().ToString("N");
            user.RefreshToken = null;
            user.RefreshTokenExpiry = null;
            await _unitOfWork.Users.UpdateAsync(user);
            emailForLog = user.Email;
            auditUserId = user.Id;
            auditUserName = user.Username;
        });

        if (failure != null) return Result.Fail(failure);

        if (auditUserId.HasValue)
        {
            await _unitOfWork.AuditLogs.LogAsync(new AuditLog
            {
                UserId = auditUserId,
                UserName = auditUserName,
                Action = "PasswordReset",
                EntityType = "User",
                EntityId = auditUserId.Value.ToString()
            });
            await _unitOfWork.SaveChangesAsync();
        }

        _logger.LogInformation("Password reset completed for {Email}", emailForLog);
        return Result.Ok("Đặt lại mật khẩu thành công. Bạn có thể đăng nhập.");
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
            new Claim(SecurityStampClaimType, user.SecurityStamp ?? "")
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

    public System.Security.Claims.ClaimsPrincipal BuildClaimsPrincipal(LoginResponse loginResponse)
    {
        var user = loginResponse.User;
        var claims = new List<System.Security.Claims.Claim>
        {
            new(System.Security.Claims.ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(System.Security.Claims.ClaimTypes.Name, user.Username),
            new(System.Security.Claims.ClaimTypes.Email, user.Email),
            new(System.Security.Claims.ClaimTypes.GivenName, user.FullName),
            new(System.Security.Claims.ClaimTypes.Role, user.Role.ToString()),
            new(SecurityStampClaimType, loginResponse.SecurityStamp ?? "")
        };

        var identity = new System.Security.Claims.ClaimsIdentity(claims,
            Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme);
        return new System.Security.Claims.ClaimsPrincipal(identity);
    }

    private static string HashToken(string token)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToBase64String(bytes);
    }
}
