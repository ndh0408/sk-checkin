using SKCheckin.Domain.Enums;

namespace SKCheckin.Application.Features.Guests.DTOs;

public record GuestDto(
    Guid Id, Guid EventId, string GuestCode, string FullName, string? DisplayName,
    string? Email, string? Phone, string? Company, string? Position,
    string? GuestGroup, string? TicketType,
    int SlotCount, int CompanionCount,
    string? TableNumber, string? SeatNumber, string? Zone,
    string InvitationCode,
    CheckinStatus CheckinStatus, DateTime? CheckinTime,
    string? CheckinGate, string? CheckinBy,
    string? Notes, bool IsVip, bool HasQrCode, DateTime CreatedAt
);

public record CreateGuestRequest(
    Guid EventId, string FullName, string? DisplayName,
    string? Email, string? Phone, string? Company, string? Position,
    string? GuestGroup, string? TicketType,
    int SlotCount = 1, int CompanionCount = 0,
    string? TableNumber = null, string? SeatNumber = null, string? Zone = null,
    string? Notes = null, bool IsVip = false
);

public record UpdateGuestRequest(
    string FullName, string? DisplayName,
    string? Email, string? Phone, string? Company, string? Position,
    string? GuestGroup, string? TicketType,
    int SlotCount = 1, int CompanionCount = 0,
    string? TableNumber = null, string? SeatNumber = null, string? Zone = null,
    string? Notes = null, bool IsVip = false
);

public record GuestImportResult(
    int TotalRows, int SuccessCount, int ErrorCount,
    List<ImportError> Errors
);

public record ImportError(int Row, string? Field, string Message);

public record GuestCheckinInfoDto(
    Guid GuestId, string FullName, string? DisplayName,
    string? Company, string? Position,
    string GuestCode, string InvitationCode,
    string? GuestGroup, string? TicketType,
    int SlotCount, int CompanionCount,
    string? TableNumber, string? SeatNumber, string? Zone,
    CheckinStatus CheckinStatus, DateTime? CheckinTime,
    string? CheckinGate, string? Notes, bool IsVip
);
