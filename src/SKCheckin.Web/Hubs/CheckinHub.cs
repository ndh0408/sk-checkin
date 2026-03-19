using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SKCheckin.Application.Contracts.Services;

namespace SKCheckin.Web.Hubs;

[Authorize]
public class CheckinHub : Hub
{
    private readonly IEventAuthorizationService _eventAuth;

    public CheckinHub(IEventAuthorizationService eventAuth)
    {
        _eventAuth = eventAuth;
    }

    public async Task JoinEvent(string eventId)
    {
        if (!Guid.TryParse(eventId, out var eid))
            throw new HubException("Invalid event ID.");

        if (!await _eventAuth.CanAccessEventAsync(eid))
            throw new HubException("Access denied.");

        await Groups.AddToGroupAsync(Context.ConnectionId, $"event-{eventId}");
    }

    public async Task LeaveEvent(string eventId)
        => await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"event-{eventId}");
}
