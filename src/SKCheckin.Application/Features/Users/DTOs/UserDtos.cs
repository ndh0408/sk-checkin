using SKCheckin.Domain.Enums;

namespace SKCheckin.Application.Features.Users.DTOs;

public record CreateUserRequest(
    string Username, string Email, string FullName,
    string Password, UserRole Role
);

public record UpdateUserRequest(
    string Email, string FullName,
    UserRole Role, bool IsActive
);

public record UserListDto(
    Guid Id, string Username, string Email,
    string FullName, UserRole Role,
    bool IsActive, DateTime? LastLoginAt, DateTime CreatedAt
);
