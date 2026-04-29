using SKCheckin.Domain.Enums;

namespace SKCheckin.Application.Features.Guests.DTOs;

public record GuestDto(
    Guid Id, Guid EventId, string GuestCode, string FullName,
    string? GuestGroup,
    int SlotCount,
    string? SeatNumber,
    string InvitationCode,
    CheckinStatus CheckinStatus, DateTime? CheckinTime,
    string? CheckinGate, string? CheckinBy,
    string? Notes, bool HasQrCode, DateTime CreatedAt
);

public record CreateGuestRequest(
    Guid EventId, string FullName,
    string? GuestGroup = null,
    int SlotCount = 1,
    string? SeatNumber = null,
    string? Notes = null
);

public record UpdateGuestRequest(
    string FullName,
    string? GuestGroup = null,
    int SlotCount = 1,
    string? SeatNumber = null,
    string? Notes = null
);

public record GuestImportResult(
    int TotalRows, int SuccessCount, int ErrorCount,
    List<ImportError> Errors
);

public record ImportError(int Row, string? Field, string Message);

public record UpdateSeatRequest(Guid GuestId, string? SeatNumber);

public record BulkCreateGuestRequest(
    Guid EventId, string NamesText, int SlotCount = 1
);

public record GuestCheckinInfoDto(
    Guid GuestId, string FullName,
    string GuestCode, string InvitationCode,
    string? GuestGroup,
    int SlotCount,
    string? SeatNumber,
    CheckinStatus CheckinStatus, DateTime? CheckinTime,
    string? CheckinGate, string? Notes
);
