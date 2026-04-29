using Microsoft.EntityFrameworkCore;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Interfaces;

namespace SKCheckin.Infrastructure.Data.Repositories;

public class CheckinRepository : Repository<Checkin>, ICheckinRepository
{
    public CheckinRepository(AppDbContext context) : base(context) { }

    public async Task<IEnumerable<Checkin>> GetRecentByEventAsync(Guid eventId, int count = 20)
        => await _dbSet.AsNoTracking()
            .Where(c => c.EventId == eventId && c.IsValid)
            .Include(c => c.Guest)
            .Include(c => c.Gate)
            .OrderByDescending(c => c.ScannedAt)
            .Take(count)
            .ToListAsync();

    public async Task<Domain.Common.CheckinAggregateStats> GetStatsByEventAsync(Guid eventId)
    {
        var validQuery = _dbSet.AsNoTracking()
            .Where(c => c.EventId == eventId && c.IsValid);

        var total = await validQuery.CountAsync();

        var byGate = await validQuery
            .GroupBy(c => c.Gate != null ? c.Gate.GateName : "Unknown")
            .Select(g => new { Key = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count);

        var byGroup = await validQuery
            .GroupBy(c => c.Guest != null ? (c.Guest.GuestGroup ?? "Unknown") : "Unknown")
            .Select(g => new { Key = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count);

        var byMinute = await validQuery
            .GroupBy(c => new { c.ScannedAt.Hour, c.ScannedAt.Minute })
            .Select(g => new { Key = $"{g.Key.Hour:D2}:{g.Key.Minute:D2}", Count = g.Count() })
            .OrderBy(g => g.Key)
            .ToDictionaryAsync(g => g.Key, g => g.Count);

        return new Domain.Common.CheckinAggregateStats(byGate, byGroup, byMinute, total);
    }
}
