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
    private readonly ICurrentUserService _currentUser;

    public EventUserService(IUnitOfWork uow, IEventAuthorizationService eventAuth, ICurrentUserService currentUser)
    {
        _uow = uow;
        _eventAuth = eventAuth;
        _currentUser = currentUser;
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

        // Tenancy: a non-superadmin can only invite users they themselves created
        // (mirroring UsersController.Index's filter). This prevents a per-event Admin
        // from promoting arbitrary global users — the prior behavior was: "QuanLy A
        // who is event-admin of event E grants any UserId in the system EventRole.X"
        // which is effectively cross-tenant privilege escalation.
        if (_currentUser.Role != UserRole.Admin)
        {
            var targetCreator = await _uow.Users.ReadOnlyQuery()
                .Where(u => u.Id == request.UserId)
                .Select(u => new { u.CreatedBy, u.Role })
                .FirstOrDefaultAsync();
            if (targetCreator == null)
                return Result.Fail(UserNotFound);
            // Allow self-assigning (re-grants a different EventRole on a self-created event).
            if (request.UserId != _currentUser.UserId &&
                !string.Equals(targetCreator.CreatedBy, _currentUser.UserName, StringComparison.OrdinalIgnoreCase))
            {
                return Result.Fail(NoPermission);
            }
        }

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

        string? failure = null;

        await _uow.ExecuteInTransactionWithRetryAsync(async () =>
        {
            var existing = await _uow.EventUsers.GetByEventAndUserAsync(eventId, userId);
            if (existing == null) return;

            // Last-admin protection: never strip the only EventRole.Admin from an event
            // (or self-remove if the caller is the only admin). The previous behavior
            // let a colluding co-admin or an absent-minded founder lock everyone out.
            if (existing.Role == EventRole.Admin)
            {
                var remainingAdmins = await _uow.EventUsers.ReadOnlyQuery()
                    .CountAsync(eu => eu.EventId == eventId
                                       && eu.Role == EventRole.Admin
                                       && eu.UserId != userId
                                       && !eu.IsDeleted);
                if (remainingAdmins == 0)
                {
                    failure = "Không thể xóa quản trị viên cuối cùng của sự kiện.";
                    return;
                }
            }

            await _uow.EventUsers.DeleteAsync(existing.Id);
        });

        if (failure != null) return Result.Fail(failure);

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
