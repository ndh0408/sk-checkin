using SKCheckin.Domain.Common;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Domain.Entities;

public class User : BaseEntity
{
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.DoiTac;
    public bool IsActive { get; set; } = true;
    public DateTime? LastLoginAt { get; set; }
    public string? LastLoginIp { get; set; }
    public string? RefreshToken { get; set; }
    public DateTime? RefreshTokenExpiry { get; set; }
    public int FailedLoginCount { get; set; }
    public DateTime? LockoutEnd { get; set; }
    public string? InvitationToken { get; set; }
    public DateTime? InvitationExpiry { get; set; }
    public bool IsPasswordSet { get; set; }
    public string? ResetPasswordToken { get; set; }
    public DateTime? ResetPasswordExpiry { get; set; }

    /// <summary>
    /// Random opaque marker rotated on logout / password change / password reset.
    /// Cookie middleware compares the value embedded in the auth ticket against the
    /// current DB stamp on every cookie validation; mismatch -> reject the principal.
    /// This is what gives Logout / ChangePassword the power to actually kill any
    /// already-issued cookie, instead of waiting for the 8 h absolute timeout.
    /// </summary>
    public string SecurityStamp { get; set; } = Guid.NewGuid().ToString("N");

    // Domain methods
    public bool IsLockedOut() => LockoutEnd.HasValue && LockoutEnd.Value > DateTime.UtcNow;

    public void RecordFailedLogin(int maxAttempts = 5, int lockoutMinutes = 15)
    {
        FailedLoginCount++;
        if (FailedLoginCount >= maxAttempts)
            LockoutEnd = DateTime.UtcNow.AddMinutes(lockoutMinutes);
    }

    public void RecordSuccessfulLogin(string? ipAddress)
    {
        FailedLoginCount = 0;
        LockoutEnd = null;
        LastLoginAt = DateTime.UtcNow;
        LastLoginIp = ipAddress;
    }
}
