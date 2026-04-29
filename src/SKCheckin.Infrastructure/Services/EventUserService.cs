using Microsoft.EntityFrameworkCore;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.EventUsers;
using SKCheckin.Application.Features.EventUsers.DTOs;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Interfaces;
using static SKCheckin.Application.Common.Msg;

namespace SKCheckin.Infrastructure.Services;

public class EventUserService : IEventUserService
{
    private readonly IUnitOfWork _uow;
    private readonly IEventAuthorizationService _eventAuth;

    public EventUserService(IUnitOfWork uow, IEventAuthorizationService eventAuth)
    {
        _uow = uow;
        _eventAuth = eventAuth;
    }

    public async Task<Result<List<EventUserDto>>> GetByEventAsync(Guid eventId)
    {
        if (!await _eventAuth.CanManageEventAsync(eventId))
            return Result<List<EventUserDto>>.Fail(NoPermission);

        var eventUsers = await _uow.EventUsers.GetByEventAsync(eventId);
        var dtos = eventUsers.Select(eu => new EventUserDto(
            eu.Id, eu.EventId, eu.UserId,
            eu.User?.Username, eu.User?.FullName, eu.User?.Email,
            eu.Role
        )).ToList();

        return Result<List<EventUserDto>>.Ok(dtos);
    }

    public async Task<Result<List<AvailableUserDto>>> GetAvailableUsersAsync(Guid eventId)
    {
        if (!await _eventAuth.CanManageEventAsync(eventId))
            return Result<List<AvailableUserDto>>.Fail(NoPermission);

        var ev = await _uow.Events.GetByIdAsync(eventId);
        if (ev == null) return Result<List<AvailableUserDto>>.Fail(EventNotFound);

        var existingUserIds = (await _uow.EventUsers.GetByEventAsync(eventId))
            .Select(eu => eu.UserId).ToHashSet();

        var allUsers = await _uow.Users.Query()
            .Where(u => u.IsActive && !u.IsDeleted)
            .ToListAsync();

        var available = allUsers
            .Where(u => !existingUserIds.Contains(u.Id))
            .Select(u => new AvailableUserDto(u.Id, u.Username, u.FullName, u.Email))
            .ToList();

        return Result<List<AvailableUserDto>>.Ok(available);
    }

    public async Task<Result> AssignAsync(Guid eventId, AssignEventUserRequest request)
    {
        if (!await _eventAuth.CanManageEventAsync(eventId))
            return Result.Fail(NoPermission);

        if (request.Role == EventRole.Admin)
            return Result.Fail(NoAssignAdminEventRole);

        // Unique index on (EventId, UserId) in EventUserConfiguration is the source of truth.
        // Wrapping in retry helper handles both the concurrency conflict (rowversion) and
        // the unique violation (two concurrent AddAsync where both saw existing == null).
        try
        {
            await _uow.ExecuteInTransactionWithRetryAsync(async () =>
            {
                var existing = await _uow.EventUsers.GetByEventAndUserAsync(eventId, request.UserId);
                if (existing != null)
                {
                    existing.Role = request.Role;
                    await _uow.EventUsers.UpdateAsync(existing);
                }
                else
                {
                    await _uow.EventUsers.AddAsync(new EventUser
                    {
                        EventId = eventId,
                        UserId = request.UserId,
                        Role = request.Role
                    });
                }
            });
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // Lost a race at the DB — another request created the EventUser at the same time.
            // Idempotent outcome: the target state is achieved, return success.
            _eventAuth.InvalidateAccess(eventId, request.UserId);
            return Result.Ok("Đã gán người dùng vào sự kiện.");
        }

        _eventAuth.InvalidateAccess(eventId, request.UserId);
        return Result.Ok("Đã gán người dùng vào sự kiện.");
    }

    public async Task<Result> RemoveAsync(Guid eventId, Guid userId)
    {
        if (!await _eventAuth.CanManageEventAsync(eventId))
            return Result.Fail(NoPermission);

        await _uow.ExecuteInTransactionWithRetryAsync(async () =>
        {
            var existing = await _uow.EventUsers.GetByEventAndUserAsync(eventId, userId);
            if (existing == null) return;
            await _uow.EventUsers.DeleteAsync(existing.Id);
        });

        _eventAuth.InvalidateAccess(eventId, userId);
        return Result.Ok("Đã xóa người dùng khỏi sự kiện.");
    }

    private static bool IsUniqueViolation(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
            if (e is Npgsql.PostgresException pg && pg.SqlState == "23505") return true;
        return false;
    }
}
