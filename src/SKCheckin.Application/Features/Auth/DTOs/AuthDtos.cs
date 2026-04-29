using SKCheckin.Domain.Enums;

namespace SKCheckin.Application.Features.Auth.DTOs;

public record LoginRequest(string Username, string Password);

public record LoginResponse(string Token, string RefreshToken, UserDto User, string? SecurityStamp = null);

public record ChangePasswordRequest(string CurrentPassword, string NewPassword, string ConfirmPassword);

public record RefreshTokenRequest(string RefreshToken);

public record ForgotPasswordRequest(string Email);

public record ResetPasswordRequest(string Token, string Password, string ConfirmPassword);

public record UserDto(
    Guid Id,
    string Username,
    string Email,
    string FullName,
    UserRole Role,
    bool IsActive,
    DateTime? LastLoginAt
);
