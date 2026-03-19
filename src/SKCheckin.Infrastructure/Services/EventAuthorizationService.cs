using SKCheckin.Application.Contracts.Services;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Interfaces;

namespace SKCheckin.Infrastructure.Services;

public class EventAuthorizationService : IEventAuthorizationService
{
    private readonly ICurrentUserService _currentUser;
    private readonly IEventUserRepository _eventUserRepo;

    public EventAuthorizationService(ICurrentUserService currentUser, IEventUserRepository eventUserRepo)
    {
        _currentUser = currentUser;
        _eventUserRepo = eventUserRepo;
    }

    public async Task<bool> CanAccessEventAsync(Guid eventId)
    {
        var role = _currentUser.Role;
        if (role is UserRole.SuperAdmin or UserRole.EventAdmin)
            return true;

        var userId = _currentUser.UserId;
        if (userId == null) return false;

        return await _eventUserRepo.HasAccessAsync(eventId, userId.Value);
    }

    public async Task<EventRole?> GetEventRoleAsync(Guid eventId)
    {
        var role = _currentUser.Role;
        if (role == UserRole.SuperAdmin) return EventRole.Admin;
        if (role == UserRole.EventAdmin) return EventRole.Admin;

        var userId = _currentUser.UserId;
        if (userId == null) return null;

        var eventUser = await _eventUserRepo.GetByEventAndUserAsync(eventId, userId.Value);
        return eventUser?.Role;
    }
}
