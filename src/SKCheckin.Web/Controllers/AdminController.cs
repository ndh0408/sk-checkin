using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Admin;
using SKCheckin.Infrastructure.Data;

namespace SKCheckin.Web.Controllers;

[Authorize(Policy = PolicyNames.SuperAdmin)]
public class AdminController : Controller
{
    private readonly IAdminStatsService _statsService;
    private readonly AppDbContext _db;

    public AdminController(IAdminStatsService statsService, AppDbContext db)
    {
        _statsService = statsService;
        _db = db;
    }

    [HttpGet("api/admin/status")]
    public async Task<IActionResult> Status()
    {
        var result = await _statsService.GetStatusAsync();
        return Ok(new { success = result.Success, data = result.Data });
    }

    public IActionResult Trash() => View();

    [HttpGet("api/admin/trash")]
    public async Task<IActionResult> GetTrash()
    {
        var cutoff = DateTime.UtcNow.AddDays(-30);

        var events = await _db.Events.IgnoreQueryFilters()
            .Where(e => e.IsDeleted && e.DeletedAt >= cutoff)
            .OrderByDescending(e => e.DeletedAt)
            .Take(100)
            .Select(e => new
            {
                e.Id, e.EventCode, e.EventName, e.DeletedAt, e.DeletedBy, e.EventDate
            })
            .ToListAsync();

        var guests = await _db.Guests.IgnoreQueryFilters()
            .Where(g => g.IsDeleted && g.DeletedAt >= cutoff)
            .OrderByDescending(g => g.DeletedAt)
            .Take(200)
            .Select(g => new
            {
                g.Id, g.EventId, g.GuestCode, g.FullName, g.DeletedAt, g.DeletedBy
            })
            .ToListAsync();

        return Ok(new { success = true, events, guests });
    }

    [HttpPost("api/admin/trash/restore")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Restore([FromBody] RestoreRequest request)
    {
        if (request.EntityType == "Event")
        {
            await using var tx = await _db.Database.BeginTransactionAsync();

            var ev = await _db.Events.IgnoreQueryFilters().FirstOrDefaultAsync(e => e.Id == request.Id);
            if (ev == null || !ev.IsDeleted)
                return NotFound(new { success = false, message = "Không tìm thấy bản ghi đã xóa." });

            ev.IsDeleted = false;
            ev.DeletedAt = null;
            ev.DeletedBy = null;

            await RestoreQueryAsync(_db.Guests.IgnoreQueryFilters().Where(g => g.EventId == request.Id && g.IsDeleted));
            await RestoreQueryAsync(_db.GuestSeatAssignments.IgnoreQueryFilters().Where(gs => gs.EventId == request.Id && gs.IsDeleted));
            await RestoreQueryAsync(_db.Checkins.IgnoreQueryFilters().Where(c => c.EventId == request.Id && c.IsDeleted));
            await RestoreQueryAsync(_db.Gates.IgnoreQueryFilters().Where(g => g.EventId == request.Id && g.IsDeleted));
            await RestoreQueryAsync(_db.EventUsers.IgnoreQueryFilters().Where(eu => eu.EventId == request.Id && eu.IsDeleted));

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return Ok(new { success = true, message = "Đã khôi phục sự kiện và toàn bộ dữ liệu liên quan." });
        }

        if (request.EntityType == "Guest")
        {
            await using var tx = await _db.Database.BeginTransactionAsync();

            var guest = await _db.Guests.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == request.Id);
            if (guest == null || !guest.IsDeleted)
                return NotFound(new { success = false, message = "Không tìm thấy khách mời đã xóa." });

            guest.IsDeleted = false;
            guest.DeletedAt = null;
            guest.DeletedBy = null;

            await RestoreQueryAsync(_db.GuestSeatAssignments.IgnoreQueryFilters().Where(gs => gs.GuestId == request.Id && gs.IsDeleted));

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return Ok(new { success = true, message = "Đã khôi phục khách mời." });
        }

        return BadRequest(new { success = false, message = "Loại entity không hỗ trợ restore." });
    }

    private static Task RestoreQueryAsync<TEntity>(IQueryable<TEntity> query)
        where TEntity : SKCheckin.Domain.Common.BaseEntity
        => query.ExecuteUpdateAsync(s => s
            .SetProperty(e => e.IsDeleted, _ => false)
            .SetProperty(e => e.DeletedAt, _ => (DateTime?)null)
            .SetProperty(e => e.DeletedBy, _ => (string?)null));
}

public record RestoreRequest(string EntityType, Guid Id);
