using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SKCheckin.Application.Contracts.Services;

namespace SKCheckin.Web.Hubs;

[Authorize]
public class DashboardHub : Hub
{
    private readonly IEventAuthorizationService _eventAuth;

    public DashboardHub(IEventAuthorizationService eventAuth)
    {
        _eventAuth = eventAuth;
    }

    public async Task JoinDashboard(string eventId)
    {
        if (!Guid.TryParse(eventId, out var eid))
            throw new HubException("Invalid event ID.");

        if (!await _eventAuth.CanAccessEventAsync(eid))
            throw new HubException("Access denied.");

        await Groups.AddToGroupAsync(Context.ConnectionId, $"dashboard-{eventId}");
    }

    public async Task LeaveDashboard(string eventId)
        => await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"dashboard-{eventId}");
}
