using SKCheckin.Domain.Enums;

namespace SKCheckin.Application.Features.Events.DTOs;

public record EventDto(
    Guid Id, string EventCode, string EventName, string? Description,
    DateTime EventDate, DateTime? EventEndDate, string? Venue, string? VenueAddress,
    EventStatus Status, Guid? DefaultTemplateId,
    int TotalGuestCount, int TotalSlotCount,
    int MaxCheckinPerGuest, bool AllowMultipleCheckin,
    DateTime? CheckinStartTime, DateTime? CheckinEndTime,
    DateTime CreatedAt, string? CreatedBy
);

public record CreateEventRequest(
    string EventName, string? Description,
    DateTime EventDate, DateTime? EventEndDate,
    string? Venue, string? VenueAddress,
    int MaxCheckinPerGuest = 1, bool AllowMultipleCheckin = false
);

public record UpdateEventRequest(
    string EventName, string? Description,
    DateTime EventDate, DateTime? EventEndDate,
    string? Venue, string? VenueAddress,
    EventStatus? Status,
    Guid? DefaultTemplateId,
    int MaxCheckinPerGuest = 1, bool AllowMultipleCheckin = false,
    DateTime? CheckinStartTime = null, DateTime? CheckinEndTime = null
);

public record EventSummaryDto(
    Guid Id, string EventCode, string EventName,
    DateTime EventDate, string? Venue, EventStatus Status,
    int TotalGuests, int CheckedInCount, double CheckinPercentage
);
