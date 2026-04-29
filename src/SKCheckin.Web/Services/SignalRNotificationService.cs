using Microsoft.AspNetCore.SignalR;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Web.Hubs;

namespace SKCheckin.Web.Services;

public class SignalRNotificationService : IRealtimeNotificationService
{
    private readonly IHubContext<CheckinHub> _checkinHub;
    private readonly IHubContext<DashboardHub> _dashboardHub;
    private readonly ILogger<SignalRNotificationService> _logger;

    public SignalRNotificationService(
        IHubContext<CheckinHub> checkinHub,
        IHubContext<DashboardHub> dashboardHub,
        ILogger<SignalRNotificationService> logger)
    {
        _checkinHub = checkinHub;
        _dashboardHub = dashboardHub;
        _logger = logger;
    }

    public async Task BroadcastCheckinAsync(Guid eventId, object checkinResponse)
    {
        try
        {
            var eventGroup = HubGroups.Event(eventId);
            var dashboardGroup = HubGroups.Dashboard(eventId);

            await Task.WhenAll(
                _checkinHub.Clients.Group(eventGroup).SendAsync("CheckinResult", checkinResponse),
                _dashboardHub.Clients.Group(dashboardGroup).SendAsync("CheckinUpdate", checkinResponse)
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "SignalR checkin broadcast failed for event {EventId}", eventId);
        }
    }

    public async Task BroadcastStatsUpdateAsync(Guid eventId, object stats)
    {
        try
        {
            var dashboardGroup = HubGroups.Dashboard(eventId);
            await _dashboardHub.Clients.Group(dashboardGroup).SendAsync("StatsUpdate", stats);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "SignalR stats broadcast failed for event {EventId}", eventId);
        }
    }

    public async Task BroadcastSeatUpdateAsync(Guid eventId, object seatUpdate)
    {
        try
        {
            var dashboardGroup = HubGroups.Dashboard(eventId);
            await _dashboardHub.Clients.Group(dashboardGroup).SendAsync("SeatUpdate", seatUpdate);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "SignalR seat broadcast failed for event {EventId}", eventId);
        }
    }
}
