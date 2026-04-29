using SKCheckin.Domain.Enums;

namespace SKCheckin.Application.Features.Events.DTOs;

public record EventDto(
    Guid Id, string EventCode, string EventName, string? Description,
    DateTime EventDate, DateTime? EventEndDate, string? Venue,
    EventStatus Status,
    int TotalGuestCount, int TotalSlotCount,
    DateTime? CheckinStartTime, DateTime? CheckinEndTime,
    DateTime CreatedAt, string? CreatedBy,
    string? BackgroundImageUrl = null
);

public record CreateEventRequest(
    string EventName, string? Description,
    DateTime EventDate, DateTime? EventEndDate,
    string? Venue,
    DateTime? CheckinStartTime = null, DateTime? CheckinEndTime = null
);

public record UpdateEventRequest(
    string EventName, string? Description,
    DateTime EventDate, DateTime? EventEndDate,
    string? Venue,
    EventStatus? Status,
    DateTime? CheckinStartTime = null, DateTime? CheckinEndTime = null,
    string? BackgroundImageUrl = null
);

public record EventSummaryDto(
    Guid Id, string EventCode, string EventName,
    DateTime EventDate, string? Venue, EventStatus Status,
    int TotalGuests, int CheckedInCount, double CheckinPercentage
);
