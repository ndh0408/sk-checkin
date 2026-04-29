using Microsoft.EntityFrameworkCore;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Interfaces;

namespace SKCheckin.Infrastructure.Data.Repositories;

public class GuestRepository : Repository<Guest>, IGuestRepository
{
    public GuestRepository(AppDbContext context) : base(context) { }

    public async Task<(List<Domain.Common.GuestListItem> Items, int TotalCount)> GetListByEventIdAsync(
        Guid eventId, int page, int pageSize,
        string? search = null, string? group = null, string? status = null,
        string? sortBy = null, bool sortDesc = false,
        DateTime? checkinFrom = null, DateTime? checkinTo = null)
    {
        // Read-only path — no tracking, no rowversion overhead.
        var query = _dbSet.AsNoTracking().Where(g => g.EventId == eventId);

        if (!string.IsNullOrWhiteSpace(search) && search.Length <= 100)
            query = query.Where(g => g.FullName.Contains(search) || g.GuestCode.Contains(search));

        if (!string.IsNullOrWhiteSpace(group))
            query = query.Where(g => g.GuestGroup == group);

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<CheckinStatus>(status, out var st))
            query = query.Where(g => g.CheckinStatus == st);

        // Checkin date range — only matches guests with CheckinTime set (i.e. actually checked in).
        if (checkinFrom.HasValue)
            query = query.Where(g => g.CheckinTime != null && g.CheckinTime >= checkinFrom.Value);
        if (checkinTo.HasValue)
            query = query.Where(g => g.CheckinTime != null && g.CheckinTime <= checkinTo.Value);

        var totalCount = await query.CountAsync();

        query = sortBy?.ToLowerInvariant() switch
        {
            "code" => sortDesc ? query.OrderByDescending(g => g.GuestCode) : query.OrderBy(g => g.GuestCode),
            "name" => sortDesc ? query.OrderByDescending(g => g.FullName) : query.OrderBy(g => g.FullName),
            "group" => sortDesc ? query.OrderByDescending(g => g.GuestGroup) : query.OrderBy(g => g.GuestGroup),
            "slots" => sortDesc ? query.OrderByDescending(g => g.SlotCount) : query.OrderBy(g => g.SlotCount),
            "status" => sortDesc ? query.OrderByDescending(g => g.CheckinStatus) : query.OrderBy(g => g.CheckinStatus),
            "checkintime" => sortDesc ? query.OrderByDescending(g => g.CheckinTime) : query.OrderBy(g => g.CheckinTime),
            "created" => sortDesc ? query.OrderByDescending(g => g.CreatedAt) : query.OrderBy(g => g.CreatedAt),
            _ => query.OrderBy(g => g.FullName)
        };

        // SELECT only the columns we need; QrToken/Notes/audit fields stay in the DB.
        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(g => new Domain.Common.GuestListItem(
                g.Id, g.EventId, g.GuestCode, g.FullName,
                g.GuestGroup, g.SlotCount, g.SeatNumber, g.InvitationCode,
                g.CheckinStatus, g.CheckinTime, g.CheckinGate, g.CheckinBy,
                g.Notes, g.QrToken != "", g.CreatedAt))
            .ToListAsync();

        return (items, totalCount);
    }

    public async Task<Guest?> GetByQrTokenAsync(string qrToken)
        => await _dbSet.Include(g => g.Event).FirstOrDefaultAsync(g => g.QrToken == qrToken);

    public async Task<Guest?> GetByInvitationCodeAsync(Guid eventId, string invitationCode)
        => await _dbSet.FirstOrDefaultAsync(g => g.EventId == eventId && g.InvitationCode == invitationCode);

    public async Task BulkInsertAsync(IEnumerable<Guest> guests)
        => await _dbSet.AddRangeAsync(guests);

    public async Task<Domain.Common.GuestStats> GetCheckinStatsAsync(Guid eventId)
    {
        var query = _dbSet.Where(g => g.EventId == eventId);

        var stats = await query
            .GroupBy(g => 1)
            .Select(g => new
            {
                Total = g.Count(),
                CheckedIn = g.Count(x => x.CheckinStatus == CheckinStatus.CheckedIn),
                NotCheckedIn = g.Count(x => x.CheckinStatus == CheckinStatus.NotCheckedIn),
                TotalSlots = g.Sum(x => x.SlotCount),
                CheckedInSlots = g.Where(x => x.CheckinStatus == CheckinStatus.CheckedIn).Sum(x => x.SlotCount)
            })
            .FirstOrDefaultAsync();

        if (stats == null)
            return new Domain.Common.GuestStats(0, 0, 0, 0, 0);

        return new Domain.Common.GuestStats(stats.Total, stats.CheckedIn, stats.NotCheckedIn, stats.TotalSlots, stats.CheckedInSlots);
    }
}
