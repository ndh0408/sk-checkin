using Microsoft.EntityFrameworkCore;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Interfaces;

namespace SKCheckin.Infrastructure.Data.Repositories;

public class CheckinRepository : Repository<Checkin>, ICheckinRepository
{
    public CheckinRepository(AppDbContext context) : base(context) { }

    public async Task<IEnumerable<Checkin>> GetRecentByEventAsync(Guid eventId, int count = 20)
        => await _dbSet.Where(c => c.EventId == eventId && c.IsValid)
            .Include(c => c.Guest)
            .Include(c => c.Gate)
            .OrderByDescending(c => c.ScannedAt)
            .Take(count)
            .ToListAsync();

    public async Task<Dictionary<string, object>> GetStatsByEventAsync(Guid eventId)
    {
        var checkins = await _dbSet.Where(c => c.EventId == eventId && c.IsValid)
            .Include(c => c.Guest).Include(c => c.Gate).ToListAsync();

        var byGate = checkins.GroupBy(c => c.Gate?.GateName ?? "Unknown")
            .ToDictionary(g => g.Key, g => (object)g.Count());
        var byGroup = checkins.GroupBy(c => c.Guest?.GuestGroup ?? "Unknown")
            .ToDictionary(g => g.Key, g => (object)g.Count());
        var byMinute = checkins.GroupBy(c => c.ScannedAt.ToString("HH:mm"))
            .OrderBy(g => g.Key)
            .ToDictionary(g => g.Key, g => (object)g.Count());

        return new Dictionary<string, object>
        {
            ["ByGate"] = byGate,
            ["ByGroup"] = byGroup,
            ["ByMinute"] = byMinute,
            ["Total"] = checkins.Count
        };
    }
}
