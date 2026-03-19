using SKCheckin.Application.Features.Checkins.DTOs;
using SKCheckin.Application.Features.Events.DTOs;

namespace SKCheckin.Application.Features.Dashboard.DTOs;

public record DashboardDto(
    EventSummaryDto EventSummary,
    CheckinStatsDto Stats,
    List<RecentCheckinDto> RecentCheckins,
    List<RecentCheckinDto> VipCheckins
);
