namespace SKCheckin.Domain.Common;

public record GuestStats(int Total, int CheckedIn, int NotCheckedIn, int TotalSlots, int CheckedInSlots);

/// <summary>
/// Projection record for the guest list view. Holds only the columns the list UI shows,
/// avoiding the cost of materializing full Guest entities (with QrToken, Notes, audit fields).
/// </summary>
public record GuestListItem(
    Guid Id,
    Guid EventId,
    string GuestCode,
    string FullName,
    string? GuestGroup,
    int SlotCount,
    string? SeatNumber,
    string InvitationCode,
    SKCheckin.Domain.Enums.CheckinStatus CheckinStatus,
    DateTime? CheckinTime,
    string? CheckinGate,
    string? CheckinBy,
    string? Notes,
    bool HasQrCode,
    DateTime CreatedAt
);

public record CheckinAggregateStats(
    Dictionary<string, int> ByGate,
    Dictionary<string, int> ByGroup,
    Dictionary<string, int> ByMinute,
    int Total
);
