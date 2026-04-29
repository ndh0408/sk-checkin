using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Checkins;
using SKCheckin.Application.Features.Checkins.DTOs;
using SKCheckin.Application.Features.Guests.DTOs;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Interfaces;
using static SKCheckin.Application.Common.BusinessRules;
using static SKCheckin.Application.Common.Msg;

namespace SKCheckin.Infrastructure.Services;

public class CheckinService : ICheckinService
{
    private static DateTime ToVnTime(DateTime utc) => TimeZoneHelper.ToVietnamTime(utc);

    private readonly IUnitOfWork _uow;
    private readonly IQrCodeService _qrService;
    private readonly ICurrentUserService _currentUser;
    private readonly IEventAuthorizationService _eventAuth;
    private readonly IMemoryCache _cache;
    private readonly ILogger<CheckinService> _logger;

    public CheckinService(IUnitOfWork uow, IQrCodeService qrService, ICurrentUserService currentUser, IEventAuthorizationService eventAuth, IMemoryCache cache, ILogger<CheckinService> logger)
    {
        _uow = uow;
        _qrService = qrService;
        _currentUser = currentUser;
        _eventAuth = eventAuth;
        _cache = cache;
        _logger = logger;
    }

    public async Task<Result<CheckinResponse>> ProcessCheckinAsync(CheckinRequest request, string? ipAddress = null)
    {
        if (!await _eventAuth.CanAccessEventAsync(request.EventId))
            return Fail(NoPermission);

        var ev = await _uow.Events.GetByIdAsync(request.EventId);
        if (ev == null)
            return Fail(EventNotFound);

        var qrResult = VerifyQrSignature(request, ev);
        if (qrResult != null)
        {
            await LogInvalidScan(request, null, qrResult.Value.reason, ipAddress);
            return Fail(qrResult.Value.message);
        }

        if (ev.TryActivate())
        {
            await _uow.Events.UpdateAsync(ev);
            await _uow.SaveChangesAsync();
        }

        if (!ev.IsCheckinOpen())
        {
            await LogInvalidScan(request, null, "Check-in window closed", ipAddress);
            return Fail(CheckinNotOpen);
        }

        return await ProcessCheckinTransactional(request, ev, ipAddress);
    }

    private async Task LogInvalidScan(CheckinRequest request, Guest? guest, string reason, string? ipAddress)
    {
        await LogCheckin(request, guest, false, reason, ipAddress);
        await _uow.SaveChangesAsync();
    }

    private (string reason, string message)? VerifyQrSignature(CheckinRequest request, Event ev)
    {
        if (!_qrService.VerifyQrToken(request.QrData, ev.QrSecret, out var eventId, out _, out _))
            return ("Invalid QR signature", InvalidQr);

        if (eventId != request.EventId)
            return ("QR does not belong to this event", QrWrongEvent);

        return null;
    }

    private async Task<Result<CheckinResponse>> ProcessCheckinTransactional(CheckinRequest request, Event ev, string? ipAddress)
    {
        _qrService.VerifyQrToken(request.QrData, ev.QrSecret, out _, out var guestId, out _);

        const int maxRetries = 3;
        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            await _uow.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            try
            {
                var evFresh = await _uow.Events.GetByIdAsync(request.EventId);
                if (evFresh == null || !evFresh.IsCheckinOpen())
                {
                    await _uow.RollbackAsync();
                    return Fail(CheckinNotOpen);
                }

                var guest = await _uow.Guests.Query()
                    .Where(g => g.Id == guestId && g.EventId == request.EventId && !g.IsDeleted)
                    .FirstOrDefaultAsync();

                var validationResult = await ValidateGuest(request, guest, ipAddress);
                if (validationResult != null)
                {
                    await _uow.SaveChangesAsync();
                    await _uow.CommitAsync();
                    return validationResult;
                }

                var gate = await ResolveGate(request);
                guest!.MarkCheckedIn(gate?.GateName, _currentUser.UserName);
                await _uow.Guests.UpdateAsync(guest);

                await LogCheckin(request, guest, true, null, ipAddress);
                await LogAudit(ev, guest, gate, ipAddress);

                await _uow.SaveChangesAsync();
                await _uow.CommitAsync();

                _cache.Remove($"stats:{request.EventId}");

                _logger.LogInformation("Checkin success: {GuestName} ({GuestCode}) at {Gate}", guest.FullName, guest.GuestCode, gate?.GateName);

                return Result<CheckinResponse>.Ok(new CheckinResponse(true, CheckinStatus.CheckedIn, MapToCheckinInfo(guest),
                    CheckinSuccess, "green"));
            }
            catch (Exception ex) when (IsTransientConflict(ex) && attempt < maxRetries)
            {
                await _uow.RollbackAsync();
                _logger.LogWarning("Serialization conflict on checkin attempt {Attempt}, retrying. Guest: {GuestId}", attempt, guestId);
                await Task.Delay(TimeSpan.FromMilliseconds(50 * attempt));
                continue;
            }
            catch (Exception ex)
            {
                await _uow.RollbackAsync();
                _logger.LogError(ex, "Checkin error for event {EventId}, guest {GuestId}", request.EventId, guestId);
                return Result<CheckinResponse>.Fail("Lỗi hệ thống, vui lòng thử lại.");
            }
        }

        _logger.LogError("Checkin exhausted {MaxRetries} retries for guest {GuestId}", maxRetries, guestId);
        return Result<CheckinResponse>.Fail("Hệ thống đang bận, vui lòng thử lại.");
    }

    private static bool IsTransientConflict(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
        {
            if (e is Npgsql.PostgresException pg && pg.SqlState == "40001") return true;
            if (e is DbUpdateConcurrencyException) return true;
        }
        return false;
    }

    private async Task<Result<CheckinResponse>?> ValidateGuest(CheckinRequest request, Guest? guest, string? ipAddress)
    {
        if (guest == null)
        {
            await LogCheckin(request, null, false, "Guest not found", ipAddress);
            return Fail(GuestNotFound);
        }

        if (string.IsNullOrEmpty(guest.QrToken))
        {
            await LogCheckin(request, guest, false, "QR not generated", ipAddress);
            return Fail(QrNotGenerated);
        }

        if (guest.QrToken != request.QrData)
        {
            await LogCheckin(request, guest, false, "QR token revoked", ipAddress);
            return Fail(QrRevoked);
        }

        if (guest.CheckinStatus == CheckinStatus.Cancelled)
        {
            await LogCheckin(request, guest, false, "Guest cancelled", ipAddress);
            var response = new CheckinResponse(false, CheckinStatus.Cancelled, MapToCheckinInfo(guest), GuestCancelled, "red");
            return Result<CheckinResponse>.Fail(response, GuestCancelled);
        }

        if (guest.CheckinStatus == CheckinStatus.CheckedIn)
        {
            await LogCheckin(request, guest, false, "Already checked in", ipAddress);
            var message = $"Khách đã check-in lúc {ToVnTime(guest.CheckinTime!.Value):HH:mm dd/MM}";
            var response = new CheckinResponse(false, CheckinStatus.CheckedIn, MapToCheckinInfo(guest), message, "yellow");
            return Result<CheckinResponse>.Fail(response, message);
        }

        return null;
    }

    private async Task<Gate?> ResolveGate(CheckinRequest request)
    {
        if (!request.GateId.HasValue) return null;
        var gate = await _uow.Gates.GetByIdAsync(request.GateId.Value);
        return gate != null && gate.EventId == request.EventId ? gate : null;
    }

    private async Task LogAudit(Event ev, Guest guest, Gate? gate, string? ipAddress)
    {
        await _uow.AuditLogs.LogAsync(new AuditLog
        {
            UserId = _currentUser.UserId,
            UserName = _currentUser.UserName,
            Action = "Checkin",
            EntityType = "Guest",
            EntityId = guest.Id.ToString(),
            EventId = ev.Id,
            EventName = ev.EventName,
            Detail = $"Check-in \"{guest.FullName}\" ({guest.SlotCount} vé){(gate != null ? $" tại cổng {gate.GateName}" : "")}",
            IpAddress = ipAddress
        });
    }

    public async Task<Result<List<RecentCheckinDto>>> GetRecentAsync(Guid eventId, int count = 20)
    {
        if (!await _eventAuth.CanAccessEventAsync(eventId))
            return Result<List<RecentCheckinDto>>.Fail(NoPermission);

        var checkins = await _uow.Checkins.GetRecentByEventAsync(eventId, count);
        var dtos = checkins.Where(c => c.Guest != null).Select(c => new RecentCheckinDto(
            c.GuestId!.Value, c.Guest!.FullName,
            c.Guest.SlotCount, c.Guest.SeatNumber,
            c.ScannedAt, c.Gate?.GateName
        )).ToList();
        return Result<List<RecentCheckinDto>>.Ok(dtos);
    }

    public async Task<Result<CheckinStatsDto>> GetStatsAsync(Guid eventId)
    {
        if (!await _eventAuth.CanAccessEventAsync(eventId))
            return Result<CheckinStatsDto>.Fail(NoPermission);

        var cacheKey = $"stats:{eventId}";
        if (_cache.TryGetValue<CheckinStatsDto>(cacheKey, out var cached) && cached != null)
            return Result<CheckinStatsDto>.Ok(cached);

        var stats = await _uow.Guests.GetCheckinStatsAsync(eventId);
        var breakdowns = await GetCheckinBreakdowns(eventId);
        var recent = await GetRecentCheckinDtos(eventId, 50);
        var timeline = await GetTimeline(eventId);

        var dto = new CheckinStatsDto(
            stats.Total, stats.TotalSlots,
            stats.CheckedIn, stats.CheckedInSlots,
            stats.NotCheckedIn,
            breakdowns.byGroup, breakdowns.byGate,
            recent, timeline
        );

        _cache.Set(cacheKey, dto, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(5)
        });
        return Result<CheckinStatsDto>.Ok(dto);
    }

    private async Task<(Dictionary<string, int> byGroup, Dictionary<string, int> byGate)> GetCheckinBreakdowns(Guid eventId)
    {
        var checkedInQuery = _uow.Guests.Query()
            .Where(g => g.EventId == eventId && !g.IsDeleted && g.CheckinStatus == CheckinStatus.CheckedIn);

        var byGroup = await GroupByField(checkedInQuery, g => g.GuestGroup);
        var byGate = await GroupByField(checkedInQuery, g => g.CheckinGate);

        return (byGroup, byGate);
    }

    private static async Task<Dictionary<string, int>> GroupByField(IQueryable<Guest> query, System.Linq.Expressions.Expression<Func<Guest, string?>> fieldSelector)
    {
        return await query
            .GroupBy(fieldSelector)
            .Select(g => new { Key = g.Key ?? "Chưa phân loại", Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count);
    }

    private async Task<List<RecentCheckinDto>> GetRecentCheckinDtos(Guid eventId, int count)
    {
        var checkins = await _uow.Checkins.GetRecentByEventAsync(eventId, count);
        return checkins.Where(c => c.Guest != null).Select(c => new RecentCheckinDto(
            c.GuestId!.Value, c.Guest!.FullName,
            c.Guest.SlotCount, c.Guest.SeatNumber,
            c.ScannedAt, c.Gate?.GateName
        )).ToList();
    }

    private async Task<List<TimelinePoint>> GetTimeline(Guid eventId)
    {
        var timelineData = await _uow.Guests.Query()
            .Where(g => g.EventId == eventId && !g.IsDeleted && g.CheckinTime.HasValue)
            .GroupBy(g => new { g.CheckinTime!.Value.Hour, g.CheckinTime!.Value.Minute })
            .Select(g => new { g.Key.Hour, g.Key.Minute, Count = g.Count() })
            .OrderBy(g => g.Hour).ThenBy(g => g.Minute)
            .ToListAsync();

        return timelineData.Select(t =>
        {
            var utcTime = new DateTime(2000, 1, 1, t.Hour, t.Minute, 0, DateTimeKind.Utc);
            return new TimelinePoint(ToVnTime(utcTime), t.Count);
        }).ToList();
    }

    public async Task<Result<CheckinResponse>> ManualCheckinAsync(Guid eventId, Guid guestId, Guid? gateId = null, string? ipAddress = null)
    {
        if (!await _eventAuth.CanAccessEventAsync(eventId))
            return Fail(NoPermission);

        // Pre-flight read so we can return user-friendly errors WITHOUT entering the
        // serializable transaction. The actual mutation re-reads inside the tx so the
        // commit is consistent under concurrent QR scans.
        var preGuest = await _uow.Guests.ReadOnlyQuery().FirstOrDefaultAsync(g => g.Id == guestId);
        if (preGuest == null || preGuest.EventId != eventId) return Fail(GuestNotFound);

        CheckinResponse? response = null;

        try
        {
            await _uow.ExecuteInTransactionWithRetryAsync(async () =>
            {
                // Re-read inside the tx — IsCheckinOpen, guest status, gate validity all
                // could have changed between the pre-flight and now.
                var ev = await _uow.Events.GetByIdAsync(eventId)
                    ?? throw new InvalidOperationException(EventNotFound);
                if (!ev.IsCheckinOpen()) throw new InvalidOperationException(CheckinNotOpen);

                var guest = await _uow.Guests.GetByIdAsync(guestId)
                    ?? throw new InvalidOperationException(GuestNotFound);
                if (guest.EventId != eventId) throw new InvalidOperationException(GuestNotFound);

                if (!guest.CanCheckin())
                {
                    var msg = guest.CheckinStatus == CheckinStatus.CheckedIn
                        ? $"Khách đã check-in lúc {ToVnTime(guest.CheckinTime!.Value):HH:mm dd/MM}"
                        : "Khách đã bị hủy!";
                    response = new CheckinResponse(false, guest.CheckinStatus, MapToCheckinInfo(guest),
                        msg, guest.CheckinStatus == CheckinStatus.CheckedIn ? "yellow" : "red");
                    return;
                }

                var gate = gateId.HasValue ? await _uow.Gates.GetByIdAsync(gateId.Value) : null;
                if (gate != null && gate.EventId != eventId) gate = null;

                guest.MarkCheckedIn(gate?.GateName, _currentUser.UserName);
                await _uow.Guests.UpdateAsync(guest);

                // Always insert a Checkin audit row for the mutation, mirroring the
                // QR-scan path. Without this, a `Manual` flow leaves only the AuditLog
                // entry but no Checkins-table row — splitting the forensic trail.
                await _uow.Checkins.AddAsync(new Checkin
                {
                    EventId = eventId,
                    GuestId = guest.Id,
                    GateId = gate?.Id,
                    ScannedBy = _currentUser.UserName ?? "System",
                    ScannedAt = DateTime.UtcNow,
                    QrData = guest.QrToken ?? "",
                    IsValid = true,
                    IpAddress = ipAddress,
                    CreatedBy = _currentUser.UserName
                });

                await _uow.AuditLogs.LogAsync(new AuditLog
                {
                    UserId = _currentUser.UserId,
                    UserName = _currentUser.UserName,
                    Action = "ManualCheckin",
                    EntityType = "Guest",
                    EntityId = guest.Id.ToString(),
                    EventId = ev.Id,
                    EventName = ev.EventName,
                    Detail = $"Check-in thủ công \"{guest.FullName}\" ({guest.SlotCount} vé)",
                    IpAddress = ipAddress
                });

                response = new CheckinResponse(true, CheckinStatus.CheckedIn, MapToCheckinInfo(guest),
                    ManualCheckinSuccess, "green");
            });
        }
        catch (InvalidOperationException ex) when (ex.Message == EventNotFound)
        {
            return Fail(EventNotFound);
        }
        catch (InvalidOperationException ex) when (ex.Message == CheckinNotOpen)
        {
            return Fail(CheckinNotOpen);
        }
        catch (InvalidOperationException ex) when (ex.Message == GuestNotFound)
        {
            return Fail(GuestNotFound);
        }

        if (response == null) return Fail("Không thể check-in.");
        _cache.Remove($"stats:{eventId}");
        _logger.LogInformation("Manual checkin attempted for guest {GuestId}: success={Success}", guestId, response.Success);
        return response.Success
            ? Result<CheckinResponse>.Ok(response)
            : Result<CheckinResponse>.Fail(response, response.Message ?? "");
    }

    public async Task<Result> UndoCheckinAsync(Guid eventId, Guid guestId, string? ipAddress = null)
    {
        var guest = await _uow.Guests.GetByIdAsync(guestId);
        if (guest == null) return Result.Fail(GuestNotFound);

        // Reject cross-event tampering: even if the controller filter passes, the body
        // EventId must match the guest's actual event.
        if (guest.EventId != eventId) return Result.Fail(NoPermission);
        if (!await _eventAuth.CanAccessEventAsync(guest.EventId))
            return Result.Fail(NoPermission);

        if (guest.CheckinStatus != CheckinStatus.CheckedIn) return Result.Fail(NotCheckedIn);

        if (guest.CheckinTime.HasValue && DateTime.UtcNow - guest.CheckinTime.Value > TimeSpan.FromMinutes(UndoCheckinMinutes))
            return Result.Fail("Chỉ có thể hoàn tác check-in trong vòng 30 phút.");

        var oldTime = guest.CheckinTime;
        var oldGate = guest.CheckinGate;
        guest.CheckinStatus = CheckinStatus.NotCheckedIn;
        guest.CheckinTime = null;
        guest.CheckinGate = null;
        guest.CheckinBy = null;
        await _uow.Guests.UpdateAsync(guest);

        await _uow.Checkins.AddAsync(new Checkin
        {
            EventId = guest.EventId,
            GuestId = guest.Id,
            ScannedBy = _currentUser.UserName ?? "System",
            ScannedAt = DateTime.UtcNow,
            QrData = guest.QrToken,
            IsValid = false,
            FailReason = "Undo checkin",
            IpAddress = ipAddress,
            CreatedBy = _currentUser.UserName
        });

        var ev = await _uow.Events.GetByIdAsync(guest.EventId);
        await _uow.AuditLogs.LogAsync(new AuditLog
        {
            UserId = _currentUser.UserId,
            UserName = _currentUser.UserName,
            Action = "UndoCheckin",
            EntityType = "Guest",
            EntityId = guest.Id.ToString(),
            EventId = guest.EventId,
            EventName = ev?.EventName,
            Detail = $"Hoàn tác check-in \"{guest.FullName}\" (check-in lúc {(oldTime.HasValue ? ToVnTime(oldTime.Value).ToString("HH:mm") : "?")} tại {oldGate ?? "?"})",
            IpAddress = ipAddress
        });

        await _uow.SaveChangesAsync();
        _cache.Remove($"stats:{guest.EventId}");
        _logger.LogInformation("Undo checkin: {GuestName} ({GuestCode})", guest.FullName, guest.GuestCode);
        return Result.Ok("Hoàn tác check-in thành công.");
    }

    private static Result<CheckinResponse> Fail(string message)
        => Result<CheckinResponse>.Fail(new CheckinResponse(false, CheckinStatus.NotCheckedIn, null, message, "red"), message);

    private async Task LogCheckin(CheckinRequest request, Guest? guest, bool isValid, string? failReason, string? ipAddress)
    {
        await _uow.Checkins.AddAsync(new Checkin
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
        });
    }

    private static GuestCheckinInfoDto MapToCheckinInfo(Guest g) => new(
        // InvitationCode is intentionally not exposed in scanner responses any more —
        // it is a pre-shared seed used only server-side for QR HMAC. Leaking it lets
        // any partner reconstruct another guest's QR off-line.
        g.Id, g.FullName,
        g.GuestCode, g.GuestGroup,
        g.SlotCount, g.SeatNumber,
        g.CheckinStatus, g.CheckinTime, g.CheckinGate, g.Notes
    );
}
