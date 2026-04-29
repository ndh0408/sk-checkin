using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Domain.Enums;
using SKCheckin.Infrastructure.Data;

namespace SKCheckin.Web.Controllers;

/// <summary>
/// Cross-cutting "Ctrl+K" command palette search. Queries events, guests and users in
/// parallel and returns the top results grouped by type so the admin can jump to any
/// record without knowing which page it lives on.
/// </summary>
[Authorize(Policy = PolicyNames.OrgMember)]
[Route("api/search")]
public class SearchController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ICurrentUserService _currentUser;

    public SearchController(AppDbContext db, ICurrentUserService currentUser, IEventAuthorizationService eventAuth)
    {
        _db = db;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<IActionResult> Global([FromQuery] string q, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(q) || q.Length < 2)
            return Ok(new { events = Array.Empty<object>(), guests = Array.Empty<object>(), users = Array.Empty<object>() });

        var needle = q.Trim();
        var role = _currentUser.Role;
        var isAdminOrManager = role == UserRole.Admin || role == UserRole.QuanLy;
        var userId = _currentUser.UserId ?? Guid.Empty;

        var eventQuery = _db.Events.AsNoTracking().Where(e => !e.IsDeleted);
        if (role != UserRole.Admin)
            eventQuery = eventQuery.Where(e => e.EventUsers.Any(eu => eu.UserId == userId && !eu.IsDeleted));
        eventQuery = eventQuery.Where(e => EF.Functions.ILike(e.EventName, $"%{needle}%")
                                        || EF.Functions.ILike(e.EventCode, $"%{needle}%"));
        var eventsTask = eventQuery
            .OrderByDescending(e => e.EventDate)
            .Take(5)
            .Select(e => new { e.Id, e.EventCode, e.EventName, e.EventDate, e.Venue })
            .ToListAsync(ct);

        var guestBaseQuery = _db.Guests.AsNoTracking().Where(g => !g.IsDeleted);
        if (role != UserRole.Admin)
        {
            guestBaseQuery = guestBaseQuery.Where(g =>
                _db.Events.Any(e => e.Id == g.EventId && e.EventUsers.Any(eu => eu.UserId == userId && !eu.IsDeleted)));
        }
        var guestsTask = guestBaseQuery
            .Where(g => EF.Functions.ILike(g.FullName, $"%{needle}%")
                     || EF.Functions.ILike(g.GuestCode, $"%{needle}%"))
            .OrderByDescending(g => g.CreatedAt)
            .Take(8)
            .Select(g => new { g.Id, g.EventId, g.GuestCode, g.FullName, g.CheckinStatus })
            .ToListAsync(ct);

        var usersQuery = _db.Users.AsNoTracking()
            .Where(u => !u.IsDeleted && isAdminOrManager && (
                EF.Functions.ILike(u.FullName, $"%{needle}%") ||
                EF.Functions.ILike(u.Username, $"%{needle}%") ||
                EF.Functions.ILike(u.Email, $"%{needle}%")));
        var usersTask = usersQuery
            .Take(5)
            .Select(u => new { u.Id, u.FullName, u.Username, u.Email, u.Role })
            .ToListAsync(ct);

        await Task.WhenAll(eventsTask, guestsTask, usersTask);

        return Ok(new
        {
            events = eventsTask.Result,
            guests = guestsTask.Result,
            users = usersTask.Result
        });
    }
}
