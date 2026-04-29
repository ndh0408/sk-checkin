using SKCheckin.Domain.Enums;

namespace SKCheckin.Application.Contracts.Services;

public interface IEventAuthorizationService
{
    Task<bool> CanAccessEventAsync(Guid eventId);
    Task<EventRole?> GetEventRoleAsync(Guid eventId);
    Task<bool> CanManageEventAsync(Guid eventId);

    /// <summary>
    /// Invalidate the cached access decision for a specific (user, event) pair.
    /// Call after EventUser assignment/removal so the affected user sees the new
    /// permission on their next request instead of waiting for the 60s TTL.
    /// </summary>
    void InvalidateAccess(Guid eventId, Guid userId);
}
