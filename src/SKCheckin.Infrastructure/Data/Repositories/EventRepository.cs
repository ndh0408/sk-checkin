using Microsoft.EntityFrameworkCore;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Interfaces;

namespace SKCheckin.Infrastructure.Data.Repositories;

public class EventRepository : Repository<Event>, IEventRepository
{
    public EventRepository(AppDbContext context) : base(context) { }

    public async Task<Event?> GetByCodeAsync(string eventCode)
        => await _dbSet.AsNoTracking().FirstOrDefaultAsync(e => e.EventCode == eventCode);

    public async Task<IEnumerable<Event>> GetActiveEventsAsync()
        => await _dbSet.AsNoTracking().Where(e => e.Status == EventStatus.Active).OrderByDescending(e => e.EventDate).ToListAsync();

    public async Task<Event?> GetWithGuestsAsync(Guid eventId)
        => await _dbSet
            .Include(e => e.Guests)
            .Include(e => e.Gates)
            .AsSplitQuery() // avoid Cartesian explosion (3000 guests × N gates)
            .FirstOrDefaultAsync(e => e.Id == eventId);
}
