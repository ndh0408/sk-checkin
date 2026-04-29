using SKCheckin.Application.Common;

namespace SKCheckin.Application.Features.Admin;

public interface IAdminStatsService
{
    Task<Result<AdminStatsDto>> GetStatusAsync();
}

public record AdminStatsDto(
    string Database,
    double DiskFreeGb,
    int TotalEvents,
    int ActiveEvents,
    int TotalGuests,
    int TotalCheckins,
    int TotalUsers,
    string ServerTime,
    string ServerTimeVn,
    string Uptime
);
