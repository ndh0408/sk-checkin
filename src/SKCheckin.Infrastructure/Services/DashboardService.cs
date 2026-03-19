using Microsoft.Extensions.Logging;
using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Checkins;
using SKCheckin.Application.Features.Dashboard;
using SKCheckin.Application.Features.Dashboard.DTOs;
using SKCheckin.Application.Features.Events;

namespace SKCheckin.Infrastructure.Services;

public class DashboardService : IDashboardService
{
    private readonly IEventService _eventService;
    private readonly ICheckinService _checkinService;
    private readonly ILogger<DashboardService> _logger;

    public DashboardService(IEventService eventService, ICheckinService checkinService, ILogger<DashboardService> logger)
    {
        _eventService = eventService;
        _checkinService = checkinService;
        _logger = logger;
    }

    public async Task<Result<DashboardDto>> GetDashboardAsync(Guid eventId)
    {
        var summaryResult = await _eventService.GetSummaryAsync(eventId);
        if (!summaryResult.Success) return Result<DashboardDto>.Fail(summaryResult.Message!);

        var statsResult = await _checkinService.GetStatsAsync(eventId);
        if (!statsResult.Success) return Result<DashboardDto>.Fail(statsResult.Message!);

        var recentResult = await _checkinService.GetRecentAsync(eventId, 20);

        var stats = statsResult.Data!;
        var recent = recentResult.Data ?? new();
        var vipCheckins = recent.Where(r => r.IsVip).ToList();

        return Result<DashboardDto>.Ok(new DashboardDto(
            summaryResult.Data!, stats, recent, vipCheckins
        ));
    }
}
