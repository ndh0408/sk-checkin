using Microsoft.EntityFrameworkCore;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Interfaces;

namespace SKCheckin.Infrastructure.Data.Repositories;

public class EventUserRepository : Repository<EventUser>, IEventUserRepository
{
    public EventUserRepository(AppDbContext context) : base(context) { }

    public async Task<EventUser?> GetByEventAndUserAsync(Guid eventId, Guid userId)
        => await Query().FirstOrDefaultAsync(eu => eu.EventId == eventId && eu.UserId == userId);

    public async Task<IEnumerable<EventUser>> GetByEventAsync(Guid eventId)
        => await Query().Include(eu => eu.User).Where(eu => eu.EventId == eventId).ToListAsync();

    public async Task<IEnumerable<EventUser>> GetByUserAsync(Guid userId)
        => await Query().Include(eu => eu.Event).Where(eu => eu.UserId == userId).ToListAsync();

    public async Task<bool> HasAccessAsync(Guid eventId, Guid userId)
        => await Query().AnyAsync(eu => eu.EventId == eventId && eu.UserId == userId);
}
