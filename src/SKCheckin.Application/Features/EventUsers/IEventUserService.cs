using SKCheckin.Application.Common;
using SKCheckin.Application.Features.EventUsers.DTOs;

namespace SKCheckin.Application.Features.EventUsers;

public interface IEventUserService
{
    Task<Result<List<EventUserDto>>> GetByEventAsync(Guid eventId);
    Task<Result<List<AvailableUserDto>>> GetAvailableUsersAsync(Guid eventId);
    Task<Result> AssignAsync(Guid eventId, AssignEventUserRequest request);
    Task<Result> RemoveAsync(Guid eventId, Guid userId);
}
