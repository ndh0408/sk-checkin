namespace SKCheckin.Application.Contracts.Services;

public interface IRealtimeNotificationService
{
    Task BroadcastCheckinAsync(Guid eventId, object checkinResponse);
    Task BroadcastStatsUpdateAsync(Guid eventId, object stats);
    Task BroadcastSeatUpdateAsync(Guid eventId, object seatUpdate);
}
