using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Checkins.DTOs;

namespace SKCheckin.Application.Features.Checkins;

public interface ICheckinService
{
    Task<Result<CheckinResponse>> ProcessCheckinAsync(CheckinRequest request, string? ipAddress = null);
    Task<Result<CheckinResponse>> ManualCheckinAsync(Guid eventId, Guid guestId, Guid? gateId = null, string? ipAddress = null);
    Task<Result> UndoCheckinAsync(Guid eventId, Guid guestId, string? ipAddress = null);
    Task<Result<List<RecentCheckinDto>>> GetRecentAsync(Guid eventId, int count = 20);
    Task<Result<CheckinStatsDto>> GetStatsAsync(Guid eventId);
}
