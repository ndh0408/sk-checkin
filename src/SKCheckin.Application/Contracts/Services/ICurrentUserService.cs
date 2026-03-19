using SKCheckin.Domain.Enums;

namespace SKCheckin.Application.Contracts.Services;

public interface ICurrentUserService
{
    Guid? UserId { get; }
    string? UserName { get; }
    UserRole? Role { get; }
    string? IpAddress { get; }
    bool IsAuthenticated { get; }
}
