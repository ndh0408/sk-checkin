using SKCheckin.Domain.Enums;

namespace SKCheckin.Application.Features.Users.DTOs;

public record CreateUserRequest(
    string FullName, string Email, UserRole Role
);

public record UpdateUserRequest(
    string Email, string FullName,
    UserRole Role, bool IsActive
);

public record SetPasswordRequest(
    string Token, string Password, string ConfirmPassword
);

public record CreateUserResult(string Token, string FullName, string Email);

public record UserListDto(
    Guid Id, string Username, string Email,
    string FullName, UserRole Role,
    bool IsActive, bool IsPasswordSet,
    DateTime? LastLoginAt, DateTime CreatedAt
);
