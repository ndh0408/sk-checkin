using Microsoft.EntityFrameworkCore;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Interfaces;

namespace SKCheckin.Infrastructure.Data.Repositories;

public class GuestRepository : Repository<Guest>, IGuestRepository
{
    public GuestRepository(AppDbContext context) : base(context) { }

    public async Task<(IEnumerable<Guest> Items, int TotalCount)> GetByEventIdAsync(
        Guid eventId, int page, int pageSize, string? search = null, string? group = null, string? status = null)
    {
        var query = _dbSet.Where(g => g.EventId == eventId);

        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(g => g.FullName.Contains(search) || g.GuestCode.Contains(search) ||
                (g.Company != null && g.Company.Contains(search)) || g.InvitationCode.Contains(search) ||
                (g.Phone != null && g.Phone.Contains(search)));

        if (!string.IsNullOrWhiteSpace(group))
            query = query.Where(g => g.GuestGroup == group);

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<CheckinStatus>(status, out var st))
            query = query.Where(g => g.CheckinStatus == st);

        var totalCount = await query.CountAsync();
        var items = await query.OrderBy(g => g.FullName)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();

        return (items, totalCount);
    }

    public async Task<Guest?> GetByQrTokenAsync(string qrToken)
        => await _dbSet.Include(g => g.Event).FirstOrDefaultAsync(g => g.QrToken == qrToken);

    public async Task<Guest?> GetByInvitationCodeAsync(Guid eventId, string invitationCode)
        => await _dbSet.FirstOrDefaultAsync(g => g.EventId == eventId && g.InvitationCode == invitationCode);

    public async Task BulkInsertAsync(IEnumerable<Guest> guests)
        => await _dbSet.AddRangeAsync(guests);

    public async Task<Dictionary<string, int>> GetCheckinStatsAsync(Guid eventId)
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
            return new Dictionary<string, int>
            {
                ["Total"] = 0, ["CheckedIn"] = 0, ["NotCheckedIn"] = 0,
                ["TotalSlots"] = 0, ["CheckedInSlots"] = 0
            };

        return new Dictionary<string, int>
        {
            ["Total"] = stats.Total,
            ["CheckedIn"] = stats.CheckedIn,
            ["NotCheckedIn"] = stats.NotCheckedIn,
            ["TotalSlots"] = stats.TotalSlots,
            ["CheckedInSlots"] = stats.CheckedInSlots
        };
    }
}
