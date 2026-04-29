using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SKCheckin.Application.Contracts.Services;

namespace SKCheckin.Web.Hubs;

[Authorize]
public class CheckinHub : Hub
{
    private readonly IEventAuthorizationService _eventAuth;
    private readonly ILogger<CheckinHub> _logger;

    public CheckinHub(IEventAuthorizationService eventAuth, ILogger<CheckinHub> logger)
    {
        _eventAuth = eventAuth;
        _logger = logger;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, HashSet<string>>
        ConnectionGroups = new();

    public async Task JoinEvent(string eventId)
    {
        if (!Guid.TryParse(eventId, out var eid))
            throw new HubException("Yêu cầu không hợp lệ.");

        if (!await _eventAuth.CanAccessEventAsync(eid))
            throw new HubException("Không có quyền truy cập.");

        var groupName = $"event-{eventId}";
        await Groups.AddToGroupAsync(Context.ConnectionId, groupName);
        ConnectionGroups.AddOrUpdate(
            Context.ConnectionId,
            _ => new HashSet<string> { groupName },
            (_, set) => { lock (set) { set.Add(groupName); } return set; });
    }

    public async Task LeaveEvent(string eventId)
    {
        var groupName = $"event-{eventId}";
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, groupName);
        if (ConnectionGroups.TryGetValue(Context.ConnectionId, out var set))
            lock (set) { set.Remove(groupName); }
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (ConnectionGroups.TryRemove(Context.ConnectionId, out var groups))
        {
            foreach (var group in groups)
                await Groups.RemoveFromGroupAsync(Context.ConnectionId, group);
        }

        if (exception != null)
            _logger.LogWarning(exception, "CheckinHub client {ConnectionId} disconnected with error", Context.ConnectionId);

        await base.OnDisconnectedAsync(exception);
    }
}
