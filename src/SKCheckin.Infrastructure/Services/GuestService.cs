using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Guests;
using SKCheckin.Application.Features.Guests.DTOs;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Interfaces;
using static SKCheckin.Application.Common.BusinessRules;
using static SKCheckin.Application.Common.Msg;

namespace SKCheckin.Infrastructure.Services;

public class GuestService : IGuestService
{
    private readonly IUnitOfWork _uow;
    private readonly IQrCodeService _qrService;
    private readonly ICurrentUserService _currentUser;
    private readonly IEventAuthorizationService _eventAuth;
    private readonly ILogger<GuestService> _logger;

    public GuestService(IUnitOfWork uow, IQrCodeService qrService, ICurrentUserService currentUser, IEventAuthorizationService eventAuth, ILogger<GuestService> logger)
    {
        _uow = uow;
        _qrService = qrService;
        _currentUser = currentUser;
        _eventAuth = eventAuth;
        _logger = logger;
    }

    public async Task<PagedResult<GuestDto>> GetByEventAsync(
        Guid eventId, int page = 1, int pageSize = 20,
        string? search = null, string? group = null, string? status = null,
        string? sortBy = null, bool sortDesc = false,
        DateTime? checkinFrom = null, DateTime? checkinTo = null)
    {
        if (!await _eventAuth.CanAccessEventAsync(eventId))
            return PagedResult<GuestDto>.Ok(new List<GuestDto>(), 0, page, pageSize);

        var (items, total) = await _uow.Guests.GetListByEventIdAsync(eventId, page, pageSize, search, group, status, sortBy, sortDesc, checkinFrom, checkinTo);
        var dtos = items.Select(MapListItemToDto).ToList();
        return PagedResult<GuestDto>.Ok(dtos, total, page, pageSize);
    }

    public async Task<Result<int>> BulkUpdateGroupAsync(Guid eventId, List<Guid> guestIds, string? newGroup)
    {
        if (guestIds == null || guestIds.Count == 0)
            return Result<int>.Fail(NoBulkSelection);
        if (guestIds.Count > MaxBulkOperationSize)
            return Result<int>.Fail($"Tối đa {MaxBulkOperationSize} khách mỗi lần.");
        if (!await _eventAuth.CanAccessEventAsync(eventId))
            return Result<int>.Fail(NoPermission);

        var cleanGroup = string.IsNullOrWhiteSpace(newGroup) ? null : newGroup.Trim();

        var affected = 0;
        await _uow.ExecuteInTransactionWithRetryAsync(async () =>
        {
            affected = await _uow.Guests.ReadOnlyQuery()
                .Where(g => g.EventId == eventId && guestIds.Contains(g.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(g => g.GuestGroup, _ => cleanGroup));

            var ev = await _uow.Events.GetByIdAsync(eventId);
            await _uow.AuditLogs.LogAsync(new AuditLog
            {
                UserId = _currentUser.UserId,
                UserName = _currentUser.UserName,
                Action = "BulkUpdateGroup",
                EntityType = "Guest",
                EntityId = eventId.ToString(),
                EventId = eventId,
                EventName = ev?.EventName,
                Detail = $"Đổi nhóm {affected} khách thành \"{cleanGroup ?? "(không nhóm)"}\"",
                IpAddress = _currentUser.IpAddress
            });
        });

        return Result<int>.Ok(affected, $"Đã đổi nhóm cho {affected} khách.");
    }

    public async Task<Result<GuestDto>> GetByIdAsync(Guid id)
    {
        var g = await _uow.Guests.GetByIdAsync(id);
        if (g == null) return Result<GuestDto>.Fail(GuestNotFound);
        if (!await _eventAuth.CanAccessEventAsync(g.EventId))
            return Result<GuestDto>.Fail(NoPermission);
        return Result<GuestDto>.Ok(MapToDto(g));
    }

    public async Task<Result<GuestDto>> CreateAsync(CreateGuestRequest request)
    {
        if (request.SlotCount < 1)
            return Result<GuestDto>.Fail(SlotCountMinimum);
        if (!await _eventAuth.CanAccessEventAsync(request.EventId))
            return Result<GuestDto>.Fail(NoPermission);

        var seatValidation = ValidateSeatLabels(request.SeatNumber, request.SlotCount);
        if (!seatValidation.Success)
            return Result<GuestDto>.Fail(seatValidation.Message!);
        var seatLabels = seatValidation.Data!;

        var ev = await _uow.Events.GetByIdAsync(request.EventId);
        if (ev == null) return Result<GuestDto>.Fail(EventNotFound);
        if (ev.Status is EventStatus.Completed or EventStatus.Cancelled)
            return Result<GuestDto>.Fail(EventClosedForGuests);

        // GuestCode is shown to staff (printed badges, scanner UI) and only needs to
        // be unique-per-event, so the short prefix is fine. InvitationCode is the
        // unforgeable secret seed for the QR HMAC and MUST be 128-bit cryptographically
        // random — see QrCodeService.NewInvitationCode.
        var guestCode = $"G-{Guid.NewGuid().ToString("N")[..8].ToUpper()}";
        var invitationCode = QrCodeService.NewInvitationCode();
        var guestId = Guid.NewGuid();

        Guest? createdGuest = null;
        try
        {
            await _uow.ExecuteInTransactionWithRetryAsync(async () =>
            {
                var evRetry = await _uow.Events.GetByIdAsync(request.EventId)
                    ?? throw new InvalidOperationException(EventNotFound);

                createdGuest = new Guest
                {
                    Id = guestId,
                    EventId = request.EventId,
                    GuestCode = guestCode,
                    FullName = request.FullName.Trim(),
                    GuestGroup = string.IsNullOrWhiteSpace(request.GuestGroup) ? null : request.GuestGroup.Trim(),
                    SlotCount = request.SlotCount,
                    Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
                    InvitationCode = invitationCode,
                    QrToken = _qrService.GenerateQrToken(request.EventId, guestId, invitationCode, evRetry.QrSecret),
                    QrGeneratedAt = DateTime.UtcNow,
                    SeatNumber = SeatAssignmentHelper.NormalizeSeatString(seatLabels)
                };

                await _uow.Guests.AddAsync(createdGuest);
                await ApplySeatAssignmentsAsync(createdGuest, seatLabels);

                evRetry.IncrementGuestCount(createdGuest.SlotCount);
                await _uow.Events.UpdateAsync(evRetry);

                await _uow.AuditLogs.LogAsync(new AuditLog
                {
                    UserId = _currentUser.UserId,
                    UserName = _currentUser.UserName,
                    Action = "CreateGuest",
                    EntityType = "Guest",
                    EntityId = createdGuest.Id.ToString(),
                    EventId = evRetry.Id,
                    EventName = evRetry.EventName,
                    Detail = $"Thêm khách \"{createdGuest.FullName}\" ({createdGuest.SlotCount} vé)",
                    IpAddress = _currentUser.IpAddress
                });
            });
        }
        catch (InvalidOperationException ex) when (TryFormatSeatConflict(ex, out var message))
        {
            return Result<GuestDto>.Fail(message);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            return Result<GuestDto>.Fail("Một hoặc nhiều ghế đã được gán cho khách khác.");
        }

        return Result<GuestDto>.Ok(MapToDto(createdGuest!));
    }

    public async Task<Result<GuestDto>> UpdateAsync(Guid id, UpdateGuestRequest request)
    {
        if (request.SlotCount < 1)
            return Result<GuestDto>.Fail(SlotCountMinimum);

        var guest = await _uow.Guests.GetByIdAsync(id);
        if (guest == null) return Result<GuestDto>.Fail(GuestNotFound);
        if (!await _eventAuth.CanAccessEventAsync(guest.EventId))
            return Result<GuestDto>.Fail(NoPermission);

        var seatValidation = ValidateSeatLabels(request.SeatNumber, request.SlotCount);
        if (!seatValidation.Success)
            return Result<GuestDto>.Fail(seatValidation.Message!);
        var seatLabels = seatValidation.Data!;

        Guest? updatedGuest = null;
        try
        {
            await _uow.ExecuteInTransactionWithRetryAsync(async () =>
            {
                updatedGuest = await _uow.Guests.GetByIdAsync(id)
                    ?? throw new InvalidOperationException(GuestNotFound);

                if (updatedGuest.CheckinStatus == CheckinStatus.CheckedIn && request.SlotCount != updatedGuest.SlotCount)
                    throw new InvalidOperationException(SlotChangeAfterCheckin);

                var oldSlotCount = updatedGuest.SlotCount;
                var eventId = updatedGuest.EventId;

                updatedGuest.FullName = request.FullName.Trim();
                updatedGuest.GuestGroup = string.IsNullOrWhiteSpace(request.GuestGroup) ? null : request.GuestGroup.Trim();
                updatedGuest.SlotCount = request.SlotCount;
                updatedGuest.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
                updatedGuest.SeatNumber = SeatAssignmentHelper.NormalizeSeatString(seatLabels);
                await ApplySeatAssignmentsAsync(updatedGuest, seatLabels);
                await _uow.Guests.UpdateAsync(updatedGuest);

                var slotDelta = request.SlotCount - oldSlotCount;
                var ev2 = await _uow.Events.GetByIdAsync(eventId);
                if (ev2 != null && slotDelta != 0)
                {
                    ev2.TotalSlotCount = Math.Max(0, ev2.TotalSlotCount + slotDelta);
                    await _uow.Events.UpdateAsync(ev2);
                }

                await _uow.AuditLogs.LogAsync(new AuditLog
                {
                    UserId = _currentUser.UserId,
                    UserName = _currentUser.UserName,
                    Action = "UpdateGuest",
                    EntityType = "Guest",
                    EntityId = updatedGuest.Id.ToString(),
                    EventId = eventId,
                    EventName = ev2?.EventName,
                    Detail = $"Sửa khách \"{updatedGuest.FullName}\" ({updatedGuest.SlotCount} vé)",
                    IpAddress = _currentUser.IpAddress
                });
            });
        }
        catch (InvalidOperationException ex) when (ex.Message == SlotChangeAfterCheckin)
        {
            return Result<GuestDto>.Fail(SlotChangeAfterCheckin);
        }
        catch (InvalidOperationException ex) when (TryFormatSeatConflict(ex, out var message))
        {
            return Result<GuestDto>.Fail(message);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            return Result<GuestDto>.Fail("Một hoặc nhiều ghế đã được gán cho khách khác.");
        }

        return Result<GuestDto>.Ok(MapToDto(updatedGuest!));
    }

    public async Task<Result> DeleteAsync(Guid id)
    {
        var guest = await _uow.Guests.GetByIdAsync(id);
        if (guest == null) return Result.Fail(GuestNotFound);
        if (!await _eventAuth.CanAccessEventAsync(guest.EventId))
            return Result.Fail(NoPermission);

        var eventId = guest.EventId;
        var slotCount = guest.SlotCount;
        var fullName = guest.FullName;

        await _uow.ExecuteInTransactionWithRetryAsync(async () =>
        {
            var ev = await _uow.Events.GetByIdAsync(eventId);
            if (ev != null)
            {
                ev.DecrementGuestCount(slotCount);
                await _uow.Events.UpdateAsync(ev);
            }

            await SoftDeleteSeatAssignmentsAsync(id);
            await _uow.Guests.SoftDeleteAsync(id);

            await _uow.AuditLogs.LogAsync(new AuditLog
            {
                UserId = _currentUser.UserId,
                UserName = _currentUser.UserName,
                Action = "DeleteGuest",
                EntityType = "Guest",
                EntityId = id.ToString(),
                EventId = eventId,
                EventName = ev?.EventName,
                Detail = $"Xóa khách \"{fullName}\"",
                IpAddress = _currentUser.IpAddress
            });
        });

        return Result.Ok("Xóa khách mời thành công.");
    }

    public async Task<Result<int>> GenerateQrCodesAsync(Guid eventId, List<Guid>? guestIds = null)
    {
        if (!await _eventAuth.CanAccessEventAsync(eventId))
            return Result<int>.Fail(NoPermission);

        var ev = await _uow.Events.GetByIdAsync(eventId);
        if (ev == null) return Result<int>.Fail(EventNotFound);

        var query = _uow.Guests.Query().Where(g => g.EventId == eventId);
        if (guestIds != null && guestIds.Any())
            query = query.Where(g => guestIds.Contains(g.Id));

        // Cap the working set so a 50k-guest "regenerate all" doesn't materialize the
        // entire change-tracker. Callers split into chunks via guestIds list when
        // re-issuing very large events.
        var guests = await query.Take(BusinessRules.MaxGuestsPerExport).ToListAsync();
        var now = DateTime.UtcNow;

        await _uow.BeginTransactionAsync();
        try
        {
            foreach (var guest in guests)
            {
                // CRITICAL: rotate the InvitationCode too. Without this the regenerated
                // QR is byte-identical to the previous one (same eventId|guestId|invCode|
                // qrSecret -> same HMAC), so admins who click "regenerate" because they
                // suspect a leak get the exact same token back — silent revocation
                // failure. Rotating gives a real new token.
                guest.InvitationCode = QrCodeService.NewInvitationCode();
                guest.QrToken = _qrService.GenerateQrToken(eventId, guest.Id, guest.InvitationCode, ev.QrSecret);
                guest.QrGeneratedAt = now;
            }

            // Audit row so admins can see who triggered a bulk regeneration.
            await _uow.AuditLogs.LogAsync(new AuditLog
            {
                UserId = _currentUser.UserId,
                UserName = _currentUser.UserName,
                Action = "GenerateQr",
                EntityType = "Event",
                EntityId = eventId.ToString(),
                EventId = eventId,
                EventName = ev.EventName,
                Detail = guestIds != null && guestIds.Any()
                    ? $"Tạo lại QR cho {guests.Count} khách (đã chọn)"
                    : $"Tạo lại QR cho {guests.Count} khách (toàn bộ)",
                IpAddress = _currentUser.IpAddress
            });

            await _uow.SaveChangesAsync();
            await _uow.CommitAsync();
        }
        catch
        {
            await _uow.RollbackAsync();
            throw;
        }

        return Result<int>.Ok(guests.Count, $"Đã tạo mã QR cho {guests.Count} khách mời.");
    }

    public async Task<Result> UpdateSeatAsync(Guid eventId, Guid guestId, string? seatNumber)
    {
        var guest = await _uow.Guests.GetByIdAsync(guestId);
        if (guest == null) return Result.Fail(GuestNotFound);
        // Reject cross-event tampering at the service layer too: even if the controller
        // filter passes, the supplied EventId must match the guest's actual event.
        if (guest.EventId != eventId) return Result.Fail(NoPermission);
        if (!await _eventAuth.CanAccessEventAsync(guest.EventId))
            return Result.Fail(NoPermission);

        var seatValidation = ValidateSeatLabels(seatNumber, guest.SlotCount);
        if (!seatValidation.Success)
            return Result.Fail(seatValidation.Message!);
        var desiredSeats = seatValidation.Data!;
        var oldSeat = guest.SeatNumber;

        try
        {
            await _uow.ExecuteInTransactionWithRetryAsync(async () =>
            {
                var g = await _uow.Guests.GetByIdAsync(guestId)
                    ?? throw new InvalidOperationException(GuestNotFound);

                await ApplySeatAssignmentsAsync(g, desiredSeats);
                await _uow.Guests.UpdateAsync(g);

                var ev = await _uow.Events.GetByIdAsync(g.EventId);
                await _uow.AuditLogs.LogAsync(new AuditLog
                {
                    UserId = _currentUser.UserId,
                    UserName = _currentUser.UserName,
                    Action = "UpdateSeat",
                    EntityType = "Guest",
                    EntityId = guestId.ToString(),
                    EventId = g.EventId,
                    EventName = ev?.EventName,
                    Detail = $"Xếp ghế \"{g.FullName}\": {oldSeat ?? "(trống)"} -> {g.SeatNumber ?? "(trống)"}",
                    OldValues = oldSeat,
                    NewValues = g.SeatNumber,
                    IpAddress = _currentUser.IpAddress
                });
            });
        }
        catch (InvalidOperationException ex) when (TryFormatSeatConflict(ex, out var message))
        {
            return Result.Fail(message);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            return Result.Fail("Một hoặc nhiều ghế đã được gán cho khách khác.");
        }

        return Result.Ok("Cập nhật chỗ ngồi thành công.");
    }

    public async Task<Result<byte[]>> GetQrImageAsync(Guid eventId, Guid guestId)
    {
        var guest = await _uow.Guests.GetByIdAsync(guestId);
        if (guest == null || string.IsNullOrEmpty(guest.QrToken))
            return Result<byte[]>.Fail("QR chưa được tạo cho khách mời này.");

        if (guest.EventId != eventId) return Result<byte[]>.Fail(NoPermission);
        if (!await _eventAuth.CanAccessEventAsync(guest.EventId))
            return Result<byte[]>.Fail(NoPermission);

        var imageBytes = _qrService.GenerateQrImage(guest.QrToken);
        return Result<byte[]>.Ok(imageBytes);
    }

    public async Task<Result> CancelGuestAsync(Guid eventId, Guid guestId)
    {
        var guest = await _uow.Guests.GetByIdAsync(guestId);
        if (guest == null) return Result.Fail(GuestNotFound);
        if (guest.EventId != eventId) return Result.Fail(NoPermission);
        if (!await _eventAuth.CanAccessEventAsync(guest.EventId))
            return Result.Fail(NoPermission);

        await _uow.ExecuteInTransactionWithRetryAsync(async () =>
        {
            var current = await _uow.Guests.GetByIdAsync(guestId)
                ?? throw new InvalidOperationException(GuestNotFound);

            current.CheckinStatus = CheckinStatus.Cancelled;
            current.RevokeQr();
            await ApplySeatAssignmentsAsync(current, Array.Empty<string>());
            await _uow.Guests.UpdateAsync(current);

            var ev = await _uow.Events.GetByIdAsync(current.EventId);
            await _uow.AuditLogs.LogAsync(new AuditLog
            {
                UserId = _currentUser.UserId,
                UserName = _currentUser.UserName,
                Action = "CancelGuest",
                EntityType = "Guest",
                EntityId = current.Id.ToString(),
                EventId = current.EventId,
                EventName = ev?.EventName,
                Detail = $"Hủy khách \"{current.FullName}\", thu hồi QR và giải phóng ghế",
                IpAddress = _currentUser.IpAddress
            });
        });

        return Result.Ok("Đã hủy khách mời, thu hồi QR và giải phóng ghế.");
    }

    public async Task<Result<GuestDto>> WalkInAsync(Guid eventId, string fullName, int slotCount = 1)
    {
        if (!await _eventAuth.CanAccessEventAsync(eventId))
            return Result<GuestDto>.Fail(NoPermission);

        var ev = await _uow.Events.GetByIdAsync(eventId);
        if (ev == null) return Result<GuestDto>.Fail(EventNotFound);
        if (!ev.IsCheckinOpen()) return Result<GuestDto>.Fail("Check-in chưa mở.");

        var guestCode = $"W-{Guid.NewGuid().ToString("N")[..8].ToUpper()}";
        var invCode = QrCodeService.NewInvitationCode("WLK");
        var guestId = Guid.NewGuid();

        Guest? created = null;
        await _uow.ExecuteInTransactionWithRetryAsync(async () =>
        {
            var evRetry = await _uow.Events.GetByIdAsync(eventId)
                ?? throw new InvalidOperationException(EventNotFound);

            created = new Guest
            {
                Id = guestId,
                EventId = eventId,
                GuestCode = guestCode,
                FullName = fullName.Trim(),
                SlotCount = Math.Max(1, slotCount),
                InvitationCode = invCode,
                QrToken = _qrService.GenerateQrToken(eventId, guestId, invCode, evRetry.QrSecret),
                QrGeneratedAt = DateTime.UtcNow
            };

            await _uow.Guests.AddAsync(created);
            evRetry.IncrementGuestCount(created.SlotCount);
            await _uow.Events.UpdateAsync(evRetry);
            await _uow.AuditLogs.LogAsync(new AuditLog
            {
                UserId = _currentUser.UserId,
                UserName = _currentUser.UserName,
                Action = "WalkIn",
                EntityType = "Guest",
                EntityId = created.Id.ToString(),
                EventId = evRetry.Id,
                EventName = evRetry.EventName,
                Detail = $"Walk-in \"{created.FullName}\" ({created.SlotCount} vé)",
                IpAddress = _currentUser.IpAddress
            });
        });

        return Result<GuestDto>.Ok(MapToDto(created!));
    }

    public async Task<Result<List<GuestDto>>> GetNotCheckedInAsync(Guid eventId, string? search = null)
    {
        if (!await _eventAuth.CanAccessEventAsync(eventId))
            return Result<List<GuestDto>>.Fail(NoPermission);

        var query = _uow.Guests.ReadOnlyQuery()
            .Where(g => g.EventId == eventId && g.CheckinStatus == CheckinStatus.NotCheckedIn);

        if (!string.IsNullOrWhiteSpace(search) && search.Length <= 100)
            query = query.Where(g => g.FullName.Contains(search) || g.GuestCode.Contains(search));

        var guests = await query.OrderBy(g => g.FullName).Take(200).ToListAsync();
        return Result<List<GuestDto>>.Ok(guests.Select(MapToDto).ToList());
    }

    public async Task<Result<int>> BulkDeleteAsync(Guid eventId, List<Guid> guestIds)
    {
        if (guestIds.Count == 0) return Result<int>.Fail(NoBulkSelection);
        if (guestIds.Count > MaxBulkOperationSize) return Result<int>.Fail($"Tối đa {MaxBulkOperationSize} khách mỗi lần xóa.");
        if (!await _eventAuth.CanAccessEventAsync(eventId))
            return Result<int>.Fail(NoPermission);

        await _uow.BeginTransactionAsync();
        try
        {
            var guests = await _uow.Guests.WhereAsync(g => guestIds.Contains(g.Id) && g.EventId == eventId);
            var ev = await _uow.Events.GetByIdAsync(eventId);

            foreach (var g in guests)
            {
                await SoftDeleteSeatAssignmentsAsync(g.Id);
                await _uow.Guests.SoftDeleteAsync(g.Id);
                if (ev != null) ev.DecrementGuestCount(g.SlotCount);
            }

            await _uow.AuditLogs.LogAsync(new AuditLog
            {
                UserId = _currentUser.UserId,
                UserName = _currentUser.UserName,
                Action = "BulkDelete",
                EntityType = "Guest",
                EntityId = eventId.ToString(),
                EventId = eventId,
                EventName = ev?.EventName,
                Detail = $"Xóa hàng loạt {guests.Count} khách mời",
                IpAddress = _currentUser.IpAddress
            });

            if (ev != null) await _uow.Events.UpdateAsync(ev);
            await _uow.SaveChangesAsync();
            await _uow.CommitAsync();
            return Result<int>.Ok(guests.Count, $"Đã xóa {guests.Count} khách mời.");
        }
        catch
        {
            await _uow.RollbackAsync();
            throw;
        }
    }

    public async Task<Result<int>> BulkCancelAsync(Guid eventId, List<Guid> guestIds)
    {
        if (guestIds.Count == 0) return Result<int>.Fail(NoBulkSelection);
        if (guestIds.Count > MaxBulkOperationSize) return Result<int>.Fail($"Tối đa {MaxBulkOperationSize} khách mỗi lần hủy.");
        if (!await _eventAuth.CanAccessEventAsync(eventId))
            return Result<int>.Fail(NoPermission);

        var affected = 0;
        await _uow.ExecuteInTransactionWithRetryAsync(async () =>
        {
            var guests = await _uow.Guests.Query()
                .Where(g => g.EventId == eventId
                         && guestIds.Contains(g.Id)
                         && g.CheckinStatus != CheckinStatus.CheckedIn)
                .ToListAsync();

            foreach (var guest in guests)
            {
                guest.CheckinStatus = CheckinStatus.Cancelled;
                guest.RevokeQr();
                await ApplySeatAssignmentsAsync(guest, Array.Empty<string>());
                await _uow.Guests.UpdateAsync(guest);
            }

            affected = guests.Count;

            var ev = await _uow.Events.GetByIdAsync(eventId);
            await _uow.AuditLogs.LogAsync(new AuditLog
            {
                UserId = _currentUser.UserId,
                UserName = _currentUser.UserName,
                Action = "BulkCancel",
                EntityType = "Guest",
                EntityId = eventId.ToString(),
                EventId = eventId,
                EventName = ev?.EventName,
                Detail = $"Hủy hàng loạt {affected} khách mời, thu hồi QR và giải phóng ghế",
                IpAddress = _currentUser.IpAddress
            });
        });

        return Result<int>.Ok(affected, $"Đã hủy {affected} khách mời.");
    }

    private async Task ApplySeatAssignmentsAsync(Guest guest, IReadOnlyList<string> desiredSeats)
    {
        var desiredSet = desiredSeats.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existingAssignments = await _uow.GuestSeats.Query()
            .Where(x => x.GuestId == guest.Id)
            .ToListAsync();

        if (desiredSeats.Count > 0)
        {
            var conflicts = await _uow.GuestSeats.ReadOnlyQuery()
                .Where(x => x.EventId == guest.EventId
                         && x.GuestId != guest.Id
                         && desiredSet.Contains(x.SeatLabel))
                .Select(x => x.SeatLabel)
                .Distinct()
                .ToListAsync();

            if (conflicts.Count > 0)
                throw new InvalidOperationException($"SEAT_TAKEN:{string.Join(",", conflicts)}");
        }

        var now = DateTime.UtcNow;
        var who = _currentUser.UserName ?? "system";

        foreach (var existing in existingAssignments.Where(x => !desiredSet.Contains(x.SeatLabel)))
        {
            existing.IsDeleted = true;
            existing.DeletedAt = now;
            existing.DeletedBy = who;
            await _uow.GuestSeats.UpdateAsync(existing);
        }

        for (var index = 0; index < desiredSeats.Count; index++)
        {
            var seatLabel = desiredSeats[index];
            var existing = existingAssignments.FirstOrDefault(x => x.SeatLabel.Equals(seatLabel, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                existing.SeatOrder = index;
                await _uow.GuestSeats.UpdateAsync(existing);
                continue;
            }

            await _uow.GuestSeats.AddAsync(new GuestSeatAssignment
            {
                EventId = guest.EventId,
                GuestId = guest.Id,
                SeatLabel = seatLabel,
                SeatOrder = index
            });
        }

        guest.SeatNumber = SeatAssignmentHelper.NormalizeSeatString(desiredSeats);
    }

    private async Task SoftDeleteSeatAssignmentsAsync(Guid guestId)
    {
        var assignments = await _uow.GuestSeats.WhereAsync(x => x.GuestId == guestId);
        var now = DateTime.UtcNow;
        var who = _currentUser.UserName ?? "system";

        foreach (var assignment in assignments)
        {
            assignment.IsDeleted = true;
            assignment.DeletedAt = now;
            assignment.DeletedBy = who;
            await _uow.GuestSeats.UpdateAsync(assignment);
        }
    }

    private static Result<IReadOnlyList<string>> ValidateSeatLabels(string? seatNumber, int slotCount)
    {
        var labels = SeatAssignmentHelper.ParseSeatLabels(seatNumber);
        if (labels.Any(x => x.Length > 50))
            return Result<IReadOnlyList<string>>.Fail("Mỗi mã ghế tối đa 50 ký tự.");
        if (labels.Count > slotCount)
            return Result<IReadOnlyList<string>>.Fail($"Không thể gán quá {slotCount} ghế cho khách này.");
        return Result<IReadOnlyList<string>>.Ok(labels);
    }

    private static bool TryFormatSeatConflict(InvalidOperationException ex, out string message)
    {
        const string prefix = "SEAT_TAKEN:";
        if (!ex.Message.StartsWith(prefix, StringComparison.Ordinal))
        {
            message = string.Empty;
            return false;
        }

        var seats = ex.Message[prefix.Length..]
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var joined = string.Join(", ", seats);
        message = seats.Length <= 1
            ? $"Ghế \"{joined}\" đã được gán cho khách khác."
            : $"Các ghế sau đã được gán cho khách khác: {joined}.";
        return true;
    }

    private static bool IsUniqueViolation(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
            if (e is Npgsql.PostgresException pg && pg.SqlState == "23505") return true;
        return false;
    }

    // InvitationCode is intentionally OMITTED from list/detail DTOs. It is the
    // unforgeable seed used server-side for QR HMAC; exposing it to any DoiTac would
    // let a partner reconstruct any guest's QR offline (combined with the leaked
    // event QrSecret… which we don't, but defense in depth).
    private static GuestDto MapListItemToDto(Domain.Common.GuestListItem g) => new(
        g.Id, g.EventId, g.GuestCode, g.FullName,
        g.GuestGroup, g.SlotCount, g.SeatNumber,
        g.CheckinStatus, g.CheckinTime, g.CheckinGate, g.CheckinBy,
        g.Notes, g.HasQrCode, g.CreatedAt
    );

    private static GuestDto MapToDto(Guest g) => new(
        g.Id, g.EventId, g.GuestCode, g.FullName,
        g.GuestGroup,
        g.SlotCount,
        g.SeatNumber,
        g.CheckinStatus, g.CheckinTime,
        g.CheckinGate, g.CheckinBy,
        g.Notes, !string.IsNullOrEmpty(g.QrToken), g.CreatedAt
    );
}
