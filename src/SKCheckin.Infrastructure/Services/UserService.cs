using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Users;
using SKCheckin.Application.Features.Users.DTOs;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Interfaces;
using static SKCheckin.Application.Common.BusinessRules;
using static SKCheckin.Application.Common.Msg;

namespace SKCheckin.Infrastructure.Services;

public class UserService : IUserService
{
    private readonly IUnitOfWork _uow;
    private readonly ICurrentUserService _currentUser;
    private readonly IEmailService _emailService;
    private readonly ILogger<UserService> _logger;

    public UserService(IUnitOfWork uow, ICurrentUserService currentUser, IEmailService emailService, ILogger<UserService> logger)
    {
        _uow = uow;
        _currentUser = currentUser;
        _emailService = emailService;
        _logger = logger;
    }

    public async Task<PagedResult<UserListDto>> GetAllAsync(int page = 1, int pageSize = 20, string? search = null, string? createdBy = null)
    {
        var query = _uow.Users.Query();
        if (!string.IsNullOrWhiteSpace(createdBy))
            query = query.Where(u => u.CreatedBy == createdBy);
        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(u => u.FullName.Contains(search) || u.Username.Contains(search) || u.Email.Contains(search));

        var total = await query.CountAsync();
        var items = await query.OrderBy(u => u.FullName)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new UserListDto(u.Id, u.Username, u.Email, u.FullName, u.Role, u.IsActive, u.IsPasswordSet, u.LastLoginAt, u.CreatedAt))
            .ToListAsync();

        return PagedResult<UserListDto>.Ok(items, total, page, pageSize);
    }

    public async Task<Result<UserListDto>> GetByIdAsync(Guid id)
    {
        var u = await _uow.Users.GetByIdAsync(id);
        if (u == null) return Result<UserListDto>.Fail(UserNotFound);
        return Result<UserListDto>.Ok(new UserListDto(u.Id, u.Username, u.Email, u.FullName, u.Role, u.IsActive, u.IsPasswordSet, u.LastLoginAt, u.CreatedAt));
    }

    public async Task<Result<UserListDto>> GetByEmailAsync(string email)
    {
        var normalizedEmail = NormalizeEmail(email);
        var u = await _uow.Users.Query().FirstOrDefaultAsync(x => x.Email.ToLower() == normalizedEmail && !x.IsDeleted);
        if (u == null) return Result<UserListDto>.Fail(UserNotFound);
        return Result<UserListDto>.Ok(new UserListDto(u.Id, u.Username, u.Email, u.FullName, u.Role, u.IsActive, u.IsPasswordSet, u.LastLoginAt, u.CreatedAt));
    }

    public async Task<Result<CreateUserResult>> CreateAsync(CreateUserRequest request)
    {
        if (_currentUser.Role != UserRole.Admin &&
            request.Role != UserRole.DoiTac && request.Role != UserRole.NhanVien)
        {
            return Result<CreateUserResult>.Fail(NoCreateRolePermission);
        }

        var normalizedEmail = NormalizeEmail(request.Email);
        var exists = await _uow.Users.Query().AnyAsync(u =>
            u.Email.ToLower() == normalizedEmail || u.Username.ToLower() == normalizedEmail);
        if (exists) return Result<CreateUserResult>.Fail(EmailExists);

        var token = GenerateInvitationToken();

        var user = new User
        {
            Username = normalizedEmail,
            Email = normalizedEmail,
            FullName = request.FullName,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString()),
            Role = request.Role,
            IsActive = true,
            IsPasswordSet = false,
            InvitationToken = HashToken(token),
            InvitationExpiry = DateTime.UtcNow.AddDays(InvitationTokenDays)
        };

        await _uow.Users.AddAsync(user);
        await _uow.AuditLogs.LogAsync(new AuditLog
        {
            UserId = _currentUser.UserId,
            UserName = _currentUser.UserName,
            Action = "InviteUser",
            EntityType = "User",
            EntityId = user.Id.ToString(),
            Detail = $"Mời \"{request.FullName}\" ({normalizedEmail}) với vai trò {request.Role}",
            IpAddress = _currentUser.IpAddress
        });
        await _uow.SaveChangesAsync();

        _logger.LogInformation("User invitation created for {Email} with role {Role}", normalizedEmail, request.Role);
        return Result<CreateUserResult>.Ok(new CreateUserResult(token, request.FullName, normalizedEmail), "Tạo lời mời thành công.");
    }

    public async Task<Result> SetPasswordAsync(SetPasswordRequest request)
    {
        if (request.Password != request.ConfirmPassword)
            return Result.Fail("Mật khẩu xác nhận không khớp.");

        var (valid, pwError) = Application.Common.PasswordPolicy.Validate(request.Password);
        if (!valid) return Result.Fail(pwError!);

        var hashedToken = HashToken(request.Token);
        var user = await _uow.Users.Query()
            .FirstOrDefaultAsync(u => u.InvitationToken == hashedToken && !u.IsDeleted);

        if (user == null)
            return Result.Fail(InvalidOrExpiredLink);

        if (user.InvitationExpiry.HasValue && user.InvitationExpiry.Value < DateTime.UtcNow)
            return Result.Fail(LinkExpired);

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);
        user.IsPasswordSet = true;
        user.InvitationToken = null;
        user.InvitationExpiry = null;

        await _uow.Users.UpdateAsync(user);
        await _uow.SaveChangesAsync();

        _logger.LogInformation("User {Email} set their password successfully", user.Email);
        return Result.Ok("Đặt mật khẩu thành công. Bạn có thể đăng nhập ngay.");
    }

    public async Task<Result<CreateUserResult>> ResendInvitationAsync(Guid userId)
    {
        var user = await _uow.Users.GetByIdAsync(userId);
        if (user == null) return Result<CreateUserResult>.Fail(UserNotFound);

        var token = GenerateInvitationToken();
        user.InvitationToken = HashToken(token);
        user.InvitationExpiry = DateTime.UtcNow.AddDays(InvitationTokenDays);

        await _uow.Users.UpdateAsync(user);
        await _uow.SaveChangesAsync();

        _logger.LogInformation("Invitation resent for {UserId} ({Email})", userId, user.Email);
        return Result<CreateUserResult>.Ok(new CreateUserResult(token, user.FullName, user.Email), "Đã tạo lại liên kết mời.");
    }

    public async Task TrySendInvitationEmailAsync(string email, string fullName, string inviteUrl)
    {
        try
        {
            await _emailService.SendInvitationEmailAsync(email, fullName, inviteUrl);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send invitation email to {Email}", email);
        }
    }

    public async Task<Result> UpdateAsync(Guid id, UpdateUserRequest request)
    {
        var user = await _uow.Users.GetByIdAsync(id);
        if (user == null) return Result.Fail(UserNotFound);

        if (_currentUser.Role != UserRole.Admin &&
            request.Role != UserRole.DoiTac && request.Role != UserRole.NhanVien)
        {
            return Result.Fail(NoRolePermission);
        }

        if (user.Role == UserRole.Admin && _currentUser.Role != UserRole.Admin)
        {
            return Result.Fail(NoEditAdmin);
        }

        var normalizedEmail = NormalizeEmail(request.Email);
        var emailTaken = await _uow.Users.Query().AnyAsync(u =>
            u.Id != id && (u.Email.ToLower() == normalizedEmail || u.Username.ToLower() == normalizedEmail));
        if (emailTaken)
            return Result.Fail(EmailExists);

        var oldRole = user.Role;
        var oldActive = user.IsActive;

        user.Email = normalizedEmail;
        user.Username = normalizedEmail;
        user.FullName = request.FullName;
        user.Role = request.Role;
        user.IsActive = request.IsActive;

        await _uow.Users.UpdateAsync(user);
        // Audit role / activation changes — without this the system has no record of
        // who changed someone's permissions or deactivated them.
        if (oldRole != user.Role || oldActive != user.IsActive)
        {
            await _uow.AuditLogs.LogAsync(new AuditLog
            {
                UserId = _currentUser.UserId,
                UserName = _currentUser.UserName,
                Action = "UpdateUser",
                EntityType = "User",
                EntityId = user.Id.ToString(),
                OldValues = $"Role={oldRole}, IsActive={oldActive}",
                NewValues = $"Role={user.Role}, IsActive={user.IsActive}",
                Detail = $"Cập nhật \"{user.FullName}\" ({user.Email})",
                IpAddress = _currentUser.IpAddress
            });
        }
        await _uow.SaveChangesAsync();
        return Result.Ok("Cập nhật người dùng thành công.");
    }

    public async Task<Result> DeleteAsync(Guid id)
    {
        var user = await _uow.Users.GetByIdAsync(id);
        if (user == null) return Result.Fail(UserNotFound);

        if (_currentUser.UserId == id)
            return Result.Fail("Không thể tự xóa tài khoản đang đăng nhập.");

        if (user.Role == UserRole.Admin)
        {
            var activeAdmins = await _uow.Users.Query()
                .CountAsync(u => u.Role == UserRole.Admin && u.IsActive && !u.IsDeleted);
            if (activeAdmins <= 1)
                return Result.Fail("Không thể xóa admin cuối cùng còn hoạt động.");
        }

        await _uow.Users.SoftDeleteAsync(id);
        await _uow.AuditLogs.LogAsync(new AuditLog
        {
            UserId = _currentUser.UserId,
            UserName = _currentUser.UserName,
            Action = "DeleteUser",
            EntityType = "User",
            EntityId = user.Id.ToString(),
            Detail = $"Xóa người dùng \"{user.FullName}\" ({user.Email})",
            IpAddress = _currentUser.IpAddress
        });
        await _uow.SaveChangesAsync();
        return Result.Ok("Xóa người dùng thành công.");
    }

    private static string GenerateInvitationToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes).Replace("+", "-").Replace("/", "_").TrimEnd('=');
    }

    private static string HashToken(string token)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToBase64String(bytes);
    }

    private static string NormalizeEmail(string email)
        => email.Trim().ToLowerInvariant();
}
