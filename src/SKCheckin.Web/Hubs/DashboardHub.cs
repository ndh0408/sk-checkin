using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SKCheckin.Application.Contracts.Services;

namespace SKCheckin.Web.Hubs;

[Authorize]
public class DashboardHub : Hub
{
    private readonly IEventAuthorizationService _eventAuth;
    private readonly ILogger<DashboardHub> _logger;

    public DashboardHub(IEventAuthorizationService eventAuth, ILogger<DashboardHub> logger)
    {
        _eventAuth = eventAuth;
        _logger = logger;
    }

    // Track which event groups each connection joined so we can clean up on disconnect.
    // ConcurrentDictionary handles concurrent join/leave from the same connection safely.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, HashSet<string>>
        ConnectionGroups = new();

    public async Task JoinDashboard(string eventId)
    {
        if (!Guid.TryParse(eventId, out var eid))
            throw new HubException("Yêu cầu không hợp lệ.");

        if (!await _eventAuth.CanAccessEventAsync(eid))
            throw new HubException("Không có quyền truy cập.");

        var groupName = $"dashboard-{eventId}";
        await Groups.AddToGroupAsync(Context.ConnectionId, groupName);
        ConnectionGroups.AddOrUpdate(
            Context.ConnectionId,
            _ => new HashSet<string> { groupName },
            (_, set) => { lock (set) { set.Add(groupName); } return set; });
    }

    public async Task LeaveDashboard(string eventId)
    {
        var groupName = $"dashboard-{eventId}";
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, groupName);
        if (ConnectionGroups.TryGetValue(Context.ConnectionId, out var set))
            lock (set) { set.Remove(groupName); }
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        // Explicitly remove from all groups this connection joined — prevents ghost group
        // entries during long-running events (8h+) where clients reconnect repeatedly.
        if (ConnectionGroups.TryRemove(Context.ConnectionId, out var groups))
        {
            foreach (var group in groups)
                await Groups.RemoveFromGroupAsync(Context.ConnectionId, group);
        }

        if (exception != null)
            _logger.LogWarning(exception, "DashboardHub client {ConnectionId} disconnected with error", Context.ConnectionId);

        await base.OnDisconnectedAsync(exception);
    }
}
