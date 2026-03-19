using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Checkins;
using SKCheckin.Application.Features.Checkins.DTOs;
using SKCheckin.Application.Features.Guests.DTOs;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Interfaces;

namespace SKCheckin.Infrastructure.Services;

public class CheckinService : ICheckinService
{
    private readonly IUnitOfWork _uow;
    private readonly IQrCodeService _qrService;
    private readonly ICurrentUserService _currentUser;
    private readonly ILogger<CheckinService> _logger;

    public CheckinService(IUnitOfWork uow, IQrCodeService qrService, ICurrentUserService currentUser, ILogger<CheckinService> logger)
    {
        _uow = uow;
        _qrService = qrService;
        _currentUser = currentUser;
        _logger = logger;
    }

    public async Task<Result<CheckinResponse>> ProcessCheckinAsync(CheckinRequest request, string? ipAddress = null)
    {
        var ev = await _uow.Events.GetByIdAsync(request.EventId);
        if (ev == null)
            return Result<CheckinResponse>.Ok(new CheckinResponse(false, CheckinStatus.NotCheckedIn, null, "Event not found.", "red"));

        // Verify QR
        if (!_qrService.VerifyQrToken(request.QrData, ev.QrSecret, out var eventId, out var guestId, out var invitationCode))
        {
            await LogCheckin(request, null, false, "Invalid QR signature", ipAddress);
            await _uow.SaveChangesAsync();
            return Result<CheckinResponse>.Ok(new CheckinResponse(false, CheckinStatus.NotCheckedIn, null, "QR code không hợp lệ!", "red"));
        }

        if (eventId != request.EventId)
        {
            await LogCheckin(request, null, false, "QR does not belong to this event", ipAddress);
            await _uow.SaveChangesAsync();
            return Result<CheckinResponse>.Ok(new CheckinResponse(false, CheckinStatus.NotCheckedIn, null, "QR không thuộc sự kiện này!", "red"));
        }

        // Check-in window validation
        if (!ev.IsCheckinOpen())
        {
            await LogCheckin(request, null, false, "Check-in window closed", ipAddress);
            await _uow.SaveChangesAsync();
            return Result<CheckinResponse>.Ok(new CheckinResponse(false, CheckinStatus.NotCheckedIn, null,
                "Check-in chưa mở hoặc đã đóng!", "red"));
        }

        // Use Serializable isolation to prevent race condition on concurrent scans
        await _uow.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
            var guest = await _uow.Guests.Query()
                .Where(g => g.Id == guestId && g.EventId == eventId && !g.IsDeleted)
                .FirstOrDefaultAsync();

            if (guest == null)
            {
                await _uow.RollbackAsync();
                await LogCheckin(request, null, false, "Guest not found", ipAddress);
                await _uow.SaveChangesAsync();
                return Result<CheckinResponse>.Ok(new CheckinResponse(false, CheckinStatus.NotCheckedIn, null, "Không tìm thấy khách mời!", "red"));
            }

            // Verify QR token matches current guest token (supports revocation)
            if (!string.IsNullOrEmpty(guest.QrToken) && guest.QrToken != request.QrData)
            {
                await _uow.RollbackAsync();
                await LogCheckin(request, guest, false, "QR token revoked", ipAddress);
                await _uow.SaveChangesAsync();
                return Result<CheckinResponse>.Ok(new CheckinResponse(false, CheckinStatus.NotCheckedIn, null, "QR code đã bị thu hồi!", "red"));
            }

            var guestInfo = MapToCheckinInfo(guest);

            // Cancelled guest
            if (guest.CheckinStatus == CheckinStatus.Cancelled)
            {
                await _uow.RollbackAsync();
                await LogCheckin(request, guest, false, "Guest cancelled", ipAddress);
                await _uow.SaveChangesAsync();
                return Result<CheckinResponse>.Ok(new CheckinResponse(false, CheckinStatus.Cancelled, guestInfo,
                    "Khách mời đã bị hủy!", "red"));
            }

            // Check-in policy: count valid checkins from DB
            var checkinCount = await _uow.Checkins.Query()
                .CountAsync(c => c.GuestId == guestId && c.EventId == eventId && c.IsValid);

            // Single check-in mode: already checked in
            if (!ev.AllowMultipleCheckin && guest.CheckinStatus == CheckinStatus.CheckedIn)
            {
                await _uow.RollbackAsync();
                await LogCheckin(request, guest, false, "Already checked in", ipAddress);
                await _uow.SaveChangesAsync();
                return Result<CheckinResponse>.Ok(new CheckinResponse(false, CheckinStatus.CheckedIn, guestInfo,
                    $"Khách đã check-in lúc {guest.CheckinTime:HH:mm dd/MM}", "yellow"));
            }

            // Multiple check-in mode: check max count
            if (ev.AllowMultipleCheckin && checkinCount >= ev.MaxCheckinPerGuest)
            {
                await _uow.RollbackAsync();
                await LogCheckin(request, guest, false, "Max checkins reached", ipAddress);
                await _uow.SaveChangesAsync();
                return Result<CheckinResponse>.Ok(new CheckinResponse(false, CheckinStatus.CheckedIn, guestInfo,
                    $"Đã đạt số lần check-in tối đa ({ev.MaxCheckinPerGuest})!", "yellow"));
            }

            // Process checkin
            var gate = request.GateId.HasValue ? await _uow.Gates.GetByIdAsync(request.GateId.Value) : null;

            guest.MarkCheckedIn(gate?.GateName, _currentUser.UserName);
            await _uow.Guests.UpdateAsync(guest);

            await LogCheckin(request, guest, true, null, ipAddress);
            await _uow.SaveChangesAsync();
            await _uow.CommitAsync();

            guestInfo = MapToCheckinInfo(guest);
            _logger.LogInformation("Checkin success: {GuestName} ({GuestCode}) at {Gate}", guest.FullName, guest.GuestCode, gate?.GateName);

            return Result<CheckinResponse>.Ok(new CheckinResponse(true, CheckinStatus.CheckedIn, guestInfo,
                "Check-in thành công!", "green"));
        }
        catch (Exception ex)
        {
            await _uow.RollbackAsync();
            _logger.LogError(ex, "Checkin error for event {EventId}, guest {GuestId}", request.EventId, guestId);
            return Result<CheckinResponse>.Ok(new CheckinResponse(false, CheckinStatus.NotCheckedIn, null,
                "Lỗi hệ thống, vui lòng thử lại!", "red"));
        }
    }

    public async Task<Result<List<RecentCheckinDto>>> GetRecentAsync(Guid eventId, int count = 20)
    {
        var checkins = await _uow.Checkins.GetRecentByEventAsync(eventId, count);
        var dtos = checkins.Where(c => c.Guest != null).Select(c => new RecentCheckinDto(
            c.GuestId!.Value, c.Guest!.FullName, c.Guest.Company,
            c.Guest.GuestGroup, c.Guest.TicketType,
            c.Guest.TableNumber, c.Guest.Zone,
            c.ScannedAt, c.Gate?.GateName, c.Guest.IsVip
        )).ToList();
        return Result<List<RecentCheckinDto>>.Ok(dtos);
    }

    public async Task<Result<CheckinStatsDto>> GetStatsAsync(Guid eventId)
    {
        var stats = await _uow.Guests.GetCheckinStatsAsync(eventId);

        // DB-level aggregation instead of loading all guests into memory
        var guestQuery = _uow.Guests.Query().Where(g => g.EventId == eventId && !g.IsDeleted);
        var checkedInQuery = guestQuery.Where(g => g.CheckinStatus == CheckinStatus.CheckedIn);

        var byGroup = await checkedInQuery
            .GroupBy(g => g.GuestGroup ?? "Unknown")
            .Select(g => new { Key = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count);

        var byGate = await checkedInQuery
            .GroupBy(g => g.CheckinGate ?? "Unknown")
            .Select(g => new { Key = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count);

        var byTicket = await checkedInQuery
            .GroupBy(g => g.TicketType ?? "Unknown")
            .Select(g => new { Key = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count);

        var byZone = await checkedInQuery
            .GroupBy(g => g.Zone ?? "Unknown")
            .Select(g => new { Key = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count);

        var checkins = await _uow.Checkins.GetRecentByEventAsync(eventId, 50);
        var recent = checkins.Where(c => c.Guest != null).Select(c => new RecentCheckinDto(
            c.GuestId!.Value, c.Guest!.FullName, c.Guest.Company,
            c.Guest.GuestGroup, c.Guest.TicketType,
            c.Guest.TableNumber, c.Guest.Zone,
            c.ScannedAt, c.Gate?.GateName, c.Guest.IsVip
        )).ToList();

        // Timeline: DB-level grouping
        var timelineData = await guestQuery
            .Where(g => g.CheckinTime.HasValue)
            .GroupBy(g => new { g.CheckinTime!.Value.Hour, g.CheckinTime!.Value.Minute })
            .Select(g => new { g.Key.Hour, g.Key.Minute, Count = g.Count() })
            .OrderBy(g => g.Hour).ThenBy(g => g.Minute)
            .ToListAsync();

        var timeline = timelineData.Select(t =>
            new TimelinePoint(new DateTime(2000, 1, 1, t.Hour, t.Minute, 0, DateTimeKind.Utc), t.Count)
        ).ToList();

        return Result<CheckinStatsDto>.Ok(new CheckinStatsDto(
            stats["Total"], stats["TotalSlots"],
            stats["CheckedIn"], stats["CheckedInSlots"],
            stats["NotCheckedIn"],
            byGroup, byGate, byTicket, byZone, recent, timeline
        ));
    }

    private async Task LogCheckin(CheckinRequest request, Guest? guest, bool isValid, string? failReason, string? ipAddress)
    {
        var checkin = new Checkin
        {
            EventId = request.EventId,
            GuestId = guest?.Id,
            GateId = request.GateId,
            ScannedBy = _currentUser.UserName ?? "System",
            ScannedAt = DateTime.UtcNow,
            QrData = request.QrData,
            IsValid = isValid,
            FailReason = failReason,
            IpAddress = ipAddress,
            CreatedBy = _currentUser.UserName
        };
        await _uow.Checkins.AddAsync(checkin);
    }

    private static GuestCheckinInfoDto MapToCheckinInfo(Guest g) => new(
        g.Id, g.FullName, g.DisplayName, g.Company, g.Position,
        g.GuestCode, g.InvitationCode, g.GuestGroup, g.TicketType,
        g.SlotCount, g.CompanionCount, g.TableNumber, g.SeatNumber, g.Zone,
        g.CheckinStatus, g.CheckinTime, g.CheckinGate, g.Notes, g.IsVip
    );
}
