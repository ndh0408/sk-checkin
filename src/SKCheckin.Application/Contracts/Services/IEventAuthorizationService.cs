using SKCheckin.Domain.Enums;

namespace SKCheckin.Application.Contracts.Services;

public interface IEventAuthorizationService
{
    /// <summary>
    /// Checks if the current user can access the given event.
    /// SuperAdmin/EventAdmin: always allowed.
    /// Others: must have an EventUser record for this event.
    /// </summary>
    Task<bool> CanAccessEventAsync(Guid eventId);

    /// <summary>
    /// Gets the user's role for a specific event, or null if no access.
    /// </summary>
    Task<EventRole?> GetEventRoleAsync(Guid eventId);
}
