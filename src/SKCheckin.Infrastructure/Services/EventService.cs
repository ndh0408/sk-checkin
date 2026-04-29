using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Events;
using SKCheckin.Application.Features.Events.DTOs;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Interfaces;
using static SKCheckin.Application.Common.Msg;

namespace SKCheckin.Infrastructure.Services;

public class EventService : IEventService
{
    private readonly IUnitOfWork _uow;
    private readonly ICurrentUserService _currentUser;
    private readonly IEventAuthorizationService _eventAuth;
    private readonly IFileStorageService _fileStorage;
    private readonly ILogger<EventService> _logger;

    public EventService(IUnitOfWork uow, ICurrentUserService currentUser, IEventAuthorizationService eventAuth, IFileStorageService fileStorage, ILogger<EventService> logger)
    {
        _uow = uow;
        _currentUser = currentUser;
        _eventAuth = eventAuth;
        _fileStorage = fileStorage;
        _logger = logger;
    }

    private static DateTime ToUtc(DateTime localTime) => TimeZoneHelper.ToUtc(localTime);
    private static DateTime? ToUtcNullable(DateTime? localTime) => TimeZoneHelper.ToUtcNullable(localTime);

    public async Task<PagedResult<EventSummaryDto>> GetAllAsync(
        int page = 1, int pageSize = 20,
        string? search = null, EventStatus? status = null,
        DateTime? fromDate = null, DateTime? toDate = null,
        string? sortBy = null, bool sortDesc = true)
    {
        var query = _uow.Events.Query();

        var role = _currentUser.Role;
        if (role != UserRole.Admin)
        {
            var userId = _currentUser.UserId;
            query = userId.HasValue
                ? query.Where(e => e.EventUsers.Any(eu => eu.UserId == userId.Value && !eu.IsDeleted))
                : query.Where(_ => false);
        }

        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(e => e.EventName.Contains(search) || e.EventCode.Contains(search));
        if (status.HasValue)
            query = query.Where(e => e.Status == status.Value);
        if (fromDate.HasValue)
            query = query.Where(e => e.EventDate >= fromDate.Value);
        if (toDate.HasValue)
            query = query.Where(e => e.EventDate <= toDate.Value);

        // Server-side sort. Whitelist sortable columns so callers can't inject.
        query = (sortBy?.ToLowerInvariant(), sortDesc) switch
        {
            ("name", true)   => query.OrderByDescending(e => e.EventName),
            ("name", false)  => query.OrderBy(e => e.EventName),
            ("code", true)   => query.OrderByDescending(e => e.EventCode),
            ("code", false)  => query.OrderBy(e => e.EventCode),
            ("venue", true)  => query.OrderByDescending(e => e.Venue),
            ("venue", false) => query.OrderBy(e => e.Venue),
            ("status", true) => query.OrderByDescending(e => e.Status),
            ("status", false)=> query.OrderBy(e => e.Status),
            ("date", false)  => query.OrderBy(e => e.EventDate),
            _                => query.OrderByDescending(e => e.EventDate) // default
        };

        var total = await query.CountAsync();
        var rawItems = await query
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(e => new {
                e.Id, e.EventCode, e.EventName, e.EventDate, e.Venue, e.Status,
                Total = e.Guests.Count(g => !g.IsDeleted),
                CheckedIn = e.Guests.Count(g => !g.IsDeleted && g.CheckinStatus == CheckinStatus.CheckedIn)
            }).ToListAsync();

        var items = rawItems.Select(e => new EventSummaryDto(
            e.Id, e.EventCode, e.EventName, e.EventDate, e.Venue, e.Status,
            e.Total, e.CheckedIn,
            e.Total == 0 ? 0.0 : Math.Round((double)e.CheckedIn / e.Total * 100, 1)
        )).ToList();

        return PagedResult<EventSummaryDto>.Ok(items, total, page, pageSize);
    }

    public async Task<Result<EventDto>> GetByIdAsync(Guid id)
    {
        var e = await _uow.Events.GetByIdAsync(id);
        if (e == null) return Result<EventDto>.Fail(EventNotFound);
        if (!await _eventAuth.CanAccessEventAsync(id))
            return Result<EventDto>.Fail(NoPermission);
        return Result<EventDto>.Ok(MapToDto(e));
    }

    public async Task<Result<EventDto>> GetByCodeAsync(string code)
    {
        var e = await _uow.Events.GetByCodeAsync(code);
        if (e == null) return Result<EventDto>.Fail(EventNotFound);
        if (!await _eventAuth.CanAccessEventAsync(e.Id))
            return Result<EventDto>.Fail(NoPermission);
        return Result<EventDto>.Ok(MapToDto(e));
    }

    public async Task<Result<EventDto>> CreateAsync(CreateEventRequest request)
    {
        var eventCode = $"EVT-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpper()}";

        var entity = new Event
        {
            EventCode = eventCode,
            EventName = request.EventName,
            Description = request.Description,
            EventDate = ToUtc(request.EventDate),
            EventEndDate = ToUtcNullable(request.EventEndDate),
            Venue = request.Venue,
            CheckinStartTime = ToUtcNullable(request.CheckinStartTime),
            CheckinEndTime = ToUtcNullable(request.CheckinEndTime),
            CreatedBy = _currentUser.UserName
        };

        await _uow.ExecuteInTransactionWithRetryAsync(async () =>
        {
            await _uow.Events.AddAsync(entity);

            if (_currentUser.UserId.HasValue)
            {
                await _uow.EventUsers.AddAsync(new EventUser
                {
                    EventId = entity.Id,
                    UserId = _currentUser.UserId.Value,
                    Role = EventRole.Admin
                });
            }

            // Audit row so admins can see who created the event. Previously only a
            // Serilog Information line existed, which is dropped at LogLevel=Warning.
            await _uow.AuditLogs.LogAsync(new AuditLog
            {
                UserId = _currentUser.UserId,
                UserName = _currentUser.UserName,
                Action = "CreateEvent",
                EntityType = "Event",
                EntityId = entity.Id.ToString(),
                EventId = entity.Id,
                EventName = entity.EventName,
                Detail = $"Tạo sự kiện \"{entity.EventName}\" ({eventCode})",
                IpAddress = _currentUser.IpAddress
            });
        });

        _logger.LogInformation("Event {EventCode} created by {User}", eventCode, _currentUser.UserName);
        return Result<EventDto>.Ok(MapToDto(entity), "Tạo sự kiện thành công.");
    }

    public async Task<Result<EventDto>> UpdateAsync(Guid id, UpdateEventRequest request)
    {
        var entity = await _uow.Events.GetByIdAsync(id);
        if (entity == null) return Result<EventDto>.Fail(EventNotFound);

        // Validate status transition before opening a transaction.
        bool willCancel = false;
        if (request.Status.HasValue && request.Status != entity.Status)
        {
            var allowed = entity.Status switch
            {
                EventStatus.Draft => request.Status is EventStatus.Active or EventStatus.Cancelled,
                EventStatus.Active => request.Status is EventStatus.Completed or EventStatus.Cancelled,
                _ => false // Completed and Cancelled are terminal
            };
            if (!allowed)
                return Result<EventDto>.Fail($"Không thể chuyển trạng thái từ {entity.Status} sang {request.Status}.");
            willCancel = request.Status == EventStatus.Cancelled;
        }

        Event? saved = null;
        await _uow.ExecuteInTransactionWithRetryAsync(async () =>
        {
            // Re-read inside retry block so xmin is fresh on the row we're about to update.
            saved = await _uow.Events.GetByIdAsync(id)
                ?? throw new InvalidOperationException(EventNotFound);

            saved.EventName = request.EventName;
            saved.Description = request.Description;
            saved.EventDate = ToUtc(request.EventDate);
            saved.EventEndDate = ToUtcNullable(request.EventEndDate);
            saved.Venue = request.Venue;
            if (request.Status.HasValue && request.Status != saved.Status)
                saved.Status = request.Status.Value;
            saved.CheckinStartTime = ToUtcNullable(request.CheckinStartTime);
            saved.CheckinEndTime = ToUtcNullable(request.CheckinEndTime);
            saved.BackgroundImageUrl = request.BackgroundImageUrl ?? saved.BackgroundImageUrl;

            await _uow.Events.UpdateAsync(saved);

            // When cancelling, revoke all guest QR codes in the SAME transaction.
            if (willCancel)
            {
                var revokedCount = await _uow.Guests.ReadOnlyQuery()
                    .Where(g => g.EventId == id && g.QrToken != "")
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(g => g.QrToken, _ => "")
                        .SetProperty(g => g.QrGeneratedAt, _ => (DateTime?)null));
                _logger.LogInformation("Event {EventCode} cancelled: revoked {Count} QR codes", saved.EventCode, revokedCount);
            }

            await _uow.AuditLogs.LogAsync(new AuditLog
            {
                UserId = _currentUser.UserId,
                UserName = _currentUser.UserName,
                Action = "UpdateEvent",
                EntityType = "Event",
                EntityId = saved.Id.ToString(),
                EventId = saved.Id,
                EventName = saved.EventName,
                Detail = willCancel
                    ? $"Cập nhật + huỷ sự kiện \"{saved.EventName}\""
                    : $"Cập nhật sự kiện \"{saved.EventName}\"",
                IpAddress = _currentUser.IpAddress
            });
        });

        return Result<EventDto>.Ok(MapToDto(saved!), "Cập nhật sự kiện thành công.");
    }

    public async Task<Result<EventSummaryDto>> GetSummaryAsync(Guid id)
    {
        var e = await _uow.Events.GetByIdAsync(id);
        if (e == null) return Result<EventSummaryDto>.Fail(EventNotFound);

        // Use DB-level COUNT instead of loading all guests into memory
        var guestQuery = _uow.Guests.ReadOnlyQuery().Where(g => g.EventId == id);
        var total = await guestQuery.CountAsync();
        var checkedIn = await guestQuery.CountAsync(g => g.CheckinStatus == CheckinStatus.CheckedIn);

        return Result<EventSummaryDto>.Ok(new EventSummaryDto(
            e.Id, e.EventCode, e.EventName, e.EventDate, e.Venue, e.Status,
            total, checkedIn, total == 0 ? 0 : Math.Round((double)checkedIn / total * 100, 1)
        ));
    }

    public async Task<Result> DeleteAsync(Guid id)
    {
        var entity = await _uow.Events.GetByIdAsync(id);
        if (entity == null) return Result.Fail(EventNotFound);

        if (entity.Status is EventStatus.Active)
            return Result.Fail(CannotDeleteActive);
        if (entity.Status is EventStatus.Completed)
            return Result.Fail(CannotDeleteCompleted);

        // Cascade soft-delete: the FK Cascade declarations only fire on hard-delete, which
        // never happens because the AuditingInterceptor rewrites Deleted → Modified.
        // So we must explicitly soft-delete child rows or they orphan with a hidden parent.
        // We use ExecuteUpdateAsync (EF Core 8 bulk) to bypass the change tracker — fast,
        // single SQL per table, and the interceptor isn't needed since we set the columns directly.
        var now = DateTime.UtcNow;
        var who = _currentUser.UserName ?? "system";

        await _uow.ExecuteInTransactionWithRetryAsync(async () =>
        {
            // Children that own a non-shared lifecycle with the event:
            await _uow.Guests.ReadOnlyQuery()
                .Where(g => g.EventId == id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(e => e.IsDeleted, _ => true)
                    .SetProperty(e => e.DeletedAt, _ => now)
                    .SetProperty(e => e.DeletedBy, _ => who));

            await _uow.GuestSeats.ReadOnlyQuery()
                .Where(gs => gs.EventId == id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(e => e.IsDeleted, _ => true)
                    .SetProperty(e => e.DeletedAt, _ => now)
                    .SetProperty(e => e.DeletedBy, _ => who));

            await _uow.Checkins.ReadOnlyQuery()
                .Where(c => c.EventId == id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(e => e.IsDeleted, _ => true)
                    .SetProperty(e => e.DeletedAt, _ => now)
                    .SetProperty(e => e.DeletedBy, _ => who));

            await _uow.Gates.ReadOnlyQuery()
                .Where(g => g.EventId == id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(e => e.IsDeleted, _ => true)
                    .SetProperty(e => e.DeletedAt, _ => now)
                    .SetProperty(e => e.DeletedBy, _ => who));

            await _uow.EventUsers.ReadOnlyQuery()
                .Where(eu => eu.EventId == id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(e => e.IsDeleted, _ => true)
                    .SetProperty(e => e.DeletedAt, _ => now)
                    .SetProperty(e => e.DeletedBy, _ => who));

            // Finally the event itself — falls through the interceptor's normal soft-delete path.
            await _uow.Events.SoftDeleteAsync(id);

            await _uow.AuditLogs.LogAsync(new Domain.Entities.AuditLog
            {
                UserId = _currentUser.UserId,
                UserName = _currentUser.UserName,
                Action = "DeleteEvent",
                EntityType = "Event",
                EntityId = id.ToString(),
                EventId = id,
                EventName = entity.EventName,
                Detail = $"Xóa sự kiện \"{entity.EventName}\" và toàn bộ khách/checkin/cổng/quyền liên quan",
                IpAddress = _currentUser.IpAddress
            });
        });

        return Result.Ok("Xóa sự kiện thành công.");
    }

    public async Task<Result<List<EventSummaryDto>>> GetCheckinOpenEventsAsync()
    {
        // Include Draft events that may auto-activate
        var query = _uow.Events.Query().Where(e => e.Status == EventStatus.Active || e.Status == EventStatus.Draft);

        // Apply same role-based filtering as GetAllAsync
        var role = _currentUser.Role;
        if (role != UserRole.Admin)
        {
            var userId = _currentUser.UserId;
            query = userId.HasValue
                ? query.Where(e => e.EventUsers.Any(eu => eu.UserId == userId.Value && !eu.IsDeleted))
                : query.Where(_ => false);
        }

        var events = await query.ToListAsync();

        // Filter using domain method IsCheckinOpen()
        var openEvents = events.Where(e => e.IsCheckinOpen()).ToList();

        // Get checkin counts
        var eventIds = openEvents.Select(e => e.Id).ToList();
        var guestStats = await _uow.Guests.ReadOnlyQuery()
            .Where(g => eventIds.Contains(g.EventId))
            .GroupBy(g => g.EventId)
            .Select(g => new { EventId = g.Key, Total = g.Count(), CheckedIn = g.Count(x => x.CheckinStatus == CheckinStatus.CheckedIn) })
            .ToListAsync();

        var items = openEvents.Select(e =>
        {
            var stats = guestStats.FirstOrDefault(s => s.EventId == e.Id);
            var total = stats?.Total ?? 0;
            var checkedIn = stats?.CheckedIn ?? 0;
            return new EventSummaryDto(e.Id, e.EventCode, e.EventName, e.EventDate, e.Venue, e.Status,
                total, checkedIn, total == 0 ? 0 : Math.Round((double)checkedIn / total * 100, 1));
        }).OrderByDescending(e => e.EventDate).ToList();

        return Result<List<EventSummaryDto>>.Ok(items);
    }

    private static EventDto MapToDto(Event e) => new(
        e.Id, e.EventCode, e.EventName, e.Description,
        e.EventDate, e.EventEndDate, e.Venue,
        e.Status,
        e.TotalGuestCount, e.TotalSlotCount,
        e.CheckinStartTime, e.CheckinEndTime,
        e.CreatedAt, e.CreatedBy,
        e.BackgroundImageUrl
    );

    public async Task<Result<EventDto>> CreateWithImageAsync(CreateEventRequest request, Stream? imageStream, string? imageFileName)
    {
        var createResult = await CreateAsync(request);
        if (!createResult.Success || imageStream == null || string.IsNullOrEmpty(imageFileName))
            return createResult;

        try
        {
            var path = await _fileStorage.SaveFileAsync(imageStream, imageFileName, "backgrounds");
            var updateRequest = new UpdateEventRequest(
                createResult.Data!.EventName, createResult.Data.Description,
                createResult.Data.EventDate, createResult.Data.EventEndDate,
                createResult.Data.Venue,
                createResult.Data.Status,
                createResult.Data.CheckinStartTime, createResult.Data.CheckinEndTime,
                BackgroundImageUrl: path
            );
            return await UpdateAsync(createResult.Data.Id, updateRequest);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save background image for event {EventId}", createResult.Data!.Id);
            return createResult; // Event created, image failed - return event anyway
        }
    }

    public async Task<Result<EventDto>> UpdateWithImageAsync(Guid id, UpdateEventRequest request, Stream? imageStream, string? imageFileName)
    {
        if (imageStream != null && !string.IsNullOrEmpty(imageFileName))
        {
            try
            {
                var path = await _fileStorage.SaveFileAsync(imageStream, imageFileName, "backgrounds");
                request = request with { BackgroundImageUrl = path };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to save background image for event {EventId}", id);
                return Result<EventDto>.Fail("Không thể lưu ảnh nền.");
            }
        }
        return await UpdateAsync(id, request);
    }
}
