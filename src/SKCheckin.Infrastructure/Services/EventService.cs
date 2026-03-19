using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Events;
using SKCheckin.Application.Features.Events.DTOs;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Interfaces;

namespace SKCheckin.Infrastructure.Services;

public class EventService : IEventService
{
    private readonly IUnitOfWork _uow;
    private readonly ICurrentUserService _currentUser;
    private readonly ILogger<EventService> _logger;

    public EventService(IUnitOfWork uow, ICurrentUserService currentUser, ILogger<EventService> logger)
    {
        _uow = uow;
        _currentUser = currentUser;
        _logger = logger;
    }

    public async Task<PagedResult<EventSummaryDto>> GetAllAsync(int page = 1, int pageSize = 20, string? search = null, EventStatus? status = null)
    {
        var query = _uow.Events.Query();

        // Viewers and non-admin roles only see events they're assigned to
        var role = _currentUser.Role;
        if (role is not (UserRole.SuperAdmin or UserRole.EventAdmin) && _currentUser.UserId.HasValue)
        {
            var userId = _currentUser.UserId.Value;
            query = query.Where(e => e.EventUsers.Any(eu => eu.UserId == userId && !eu.IsDeleted));
        }

        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(e => e.EventName.Contains(search) || e.EventCode.Contains(search));
        if (status.HasValue)
            query = query.Where(e => e.Status == status.Value);

        var total = await query.CountAsync();
        var items = await query.OrderByDescending(e => e.EventDate)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(e => new EventSummaryDto(
                e.Id, e.EventCode, e.EventName, e.EventDate, e.Venue, e.Status,
                e.Guests.Count(g => !g.IsDeleted),
                e.Guests.Count(g => !g.IsDeleted && g.CheckinStatus == CheckinStatus.CheckedIn),
                e.Guests.Count(g => !g.IsDeleted) == 0 ? 0 :
                    Math.Round((double)e.Guests.Count(g => !g.IsDeleted && g.CheckinStatus == CheckinStatus.CheckedIn) / e.Guests.Count(g => !g.IsDeleted) * 100, 1)
            )).ToListAsync();

        return PagedResult<EventSummaryDto>.Ok(items, total, page, pageSize);
    }

    public async Task<Result<EventDto>> GetByIdAsync(Guid id)
    {
        var e = await _uow.Events.GetByIdAsync(id);
        if (e == null) return Result<EventDto>.Fail("Event not found.");
        return Result<EventDto>.Ok(MapToDto(e));
    }

    public async Task<Result<EventDto>> GetByCodeAsync(string code)
    {
        var e = await _uow.Events.GetByCodeAsync(code);
        if (e == null) return Result<EventDto>.Fail("Event not found.");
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
            EventDate = request.EventDate,
            EventEndDate = request.EventEndDate,
            Venue = request.Venue,
            VenueAddress = request.VenueAddress,
            MaxCheckinPerGuest = request.MaxCheckinPerGuest,
            AllowMultipleCheckin = request.AllowMultipleCheckin,
            CreatedBy = _currentUser.UserName
        };

        await _uow.Events.AddAsync(entity);
        await _uow.SaveChangesAsync();

        _logger.LogInformation("Event {EventCode} created by {User}", eventCode, _currentUser.UserName);
        return Result<EventDto>.Ok(MapToDto(entity), "Event created successfully.");
    }

    public async Task<Result<EventDto>> UpdateAsync(Guid id, UpdateEventRequest request)
    {
        var entity = await _uow.Events.GetByIdAsync(id);
        if (entity == null) return Result<EventDto>.Fail("Event not found.");

        entity.EventName = request.EventName;
        entity.Description = request.Description;
        entity.EventDate = request.EventDate;
        entity.EventEndDate = request.EventEndDate;
        entity.Venue = request.Venue;
        entity.VenueAddress = request.VenueAddress;
        entity.Status = request.Status ?? entity.Status;
        entity.DefaultTemplateId = request.DefaultTemplateId ?? entity.DefaultTemplateId;
        entity.MaxCheckinPerGuest = request.MaxCheckinPerGuest;
        entity.AllowMultipleCheckin = request.AllowMultipleCheckin;
        entity.CheckinStartTime = request.CheckinStartTime;
        entity.CheckinEndTime = request.CheckinEndTime;
        entity.UpdatedBy = _currentUser.UserName;

        await _uow.Events.UpdateAsync(entity);
        await _uow.SaveChangesAsync();

        return Result<EventDto>.Ok(MapToDto(entity), "Event updated.");
    }

    public async Task<Result<EventDto>> CloneAsync(Guid id)
    {
        var source = await _uow.Events.GetWithGuestsAsync(id);
        if (source == null) return Result<EventDto>.Fail("Event not found.");

        var newEvent = new Event
        {
            EventCode = $"EVT-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpper()}",
            EventName = $"{source.EventName} (Copy)",
            Description = source.Description,
            EventDate = source.EventDate,
            Venue = source.Venue,
            VenueAddress = source.VenueAddress,
            MaxCheckinPerGuest = source.MaxCheckinPerGuest,
            AllowMultipleCheckin = source.AllowMultipleCheckin,
            DefaultTemplateId = source.DefaultTemplateId,
            CreatedBy = _currentUser.UserName
        };

        await _uow.Events.AddAsync(newEvent);
        await _uow.SaveChangesAsync();

        return Result<EventDto>.Ok(MapToDto(newEvent), "Event cloned.");
    }

    public async Task<Result<EventSummaryDto>> GetSummaryAsync(Guid id)
    {
        var e = await _uow.Events.GetWithGuestsAsync(id);
        if (e == null) return Result<EventSummaryDto>.Fail("Event not found.");

        var total = e.Guests.Count(g => !g.IsDeleted);
        var checkedIn = e.Guests.Count(g => !g.IsDeleted && g.CheckinStatus == CheckinStatus.CheckedIn);

        return Result<EventSummaryDto>.Ok(new EventSummaryDto(
            e.Id, e.EventCode, e.EventName, e.EventDate, e.Venue, e.Status,
            total, checkedIn, total == 0 ? 0 : Math.Round((double)checkedIn / total * 100, 1)
        ));
    }

    public async Task<Result> DeleteAsync(Guid id)
    {
        await _uow.Events.SoftDeleteAsync(id);
        await _uow.SaveChangesAsync();
        return Result.Ok("Event deleted.");
    }

    private static EventDto MapToDto(Event e) => new(
        e.Id, e.EventCode, e.EventName, e.Description,
        e.EventDate, e.EventEndDate, e.Venue, e.VenueAddress,
        e.Status, e.DefaultTemplateId,
        e.TotalGuestCount, e.TotalSlotCount,
        e.MaxCheckinPerGuest, e.AllowMultipleCheckin,
        e.CheckinStartTime, e.CheckinEndTime,
        e.CreatedAt, e.CreatedBy
    );
}
