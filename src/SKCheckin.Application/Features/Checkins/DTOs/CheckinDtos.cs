using SKCheckin.Application.Features.Guests.DTOs;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Application.Features.Checkins.DTOs;

public record CheckinRequest(string QrData, Guid EventId, Guid? GateId = null, string? DeviceId = null);

public record CheckinResponse(
    bool Success,
    CheckinStatus Status,
    GuestCheckinInfoDto? Guest,
    string Message,
    string Color // "green", "yellow", "red"
);

public record CheckinStatsDto(
    int TotalGuests, int TotalSlots,
    int CheckedInGuests, int CheckedInSlots,
    int NotCheckedIn,
    Dictionary<string, int> ByGroup,
    Dictionary<string, int> ByGate,
    List<RecentCheckinDto> RecentCheckins,
    List<TimelinePoint> CheckinsByMinute
);

public record RecentCheckinDto(
    Guid GuestId, string FullName,
    int SlotCount, string? SeatNumber,
    DateTime CheckinTime, string? Gate
);

public record TimelinePoint(DateTime Time, int Count);
