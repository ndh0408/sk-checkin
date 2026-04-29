using Microsoft.Extensions.Logging;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Checkins;
using SKCheckin.Application.Features.Dashboard;
using SKCheckin.Application.Features.Dashboard.DTOs;
using SKCheckin.Application.Features.Events;

namespace SKCheckin.Infrastructure.Services;

public class DashboardService : IDashboardService
{
    private readonly IEventService _eventService;
    private readonly ICheckinService _checkinService;
    private readonly IEventAuthorizationService _eventAuth;
    private readonly ILogger<DashboardService> _logger;

    public DashboardService(IEventService eventService, ICheckinService checkinService, IEventAuthorizationService eventAuth, ILogger<DashboardService> logger)
    {
        _eventService = eventService;
        _checkinService = checkinService;
        _eventAuth = eventAuth;
        _logger = logger;
    }

    public async Task<Result<DashboardDto>> GetDashboardAsync(Guid eventId)
    {
        if (!await _eventAuth.CanAccessEventAsync(eventId))
            return Result<DashboardDto>.Fail("Không có quyền truy cập sự kiện này.");

        var summaryResult = await _eventService.GetSummaryAsync(eventId);
        if (!summaryResult.Success) return Result<DashboardDto>.Fail(summaryResult.Message!);

        var statsResult = await _checkinService.GetStatsAsync(eventId);
        if (!statsResult.Success) return Result<DashboardDto>.Fail(statsResult.Message!);

        var recentResult = await _checkinService.GetRecentAsync(eventId, 20);

        var stats = statsResult.Data!;
        var recent = recentResult.Data ?? new();

        return Result<DashboardDto>.Ok(new DashboardDto(
            summaryResult.Data!, stats, recent
        ));
    }
}
