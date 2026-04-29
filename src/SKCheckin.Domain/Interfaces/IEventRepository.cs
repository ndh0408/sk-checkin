using SKCheckin.Domain.Entities;

namespace SKCheckin.Domain.Interfaces;

public interface IEventRepository : IRepository<Event>
{
    Task<Event?> GetByCodeAsync(string eventCode);
    Task<IEnumerable<Event>> GetActiveEventsAsync();
    Task<Event?> GetWithGuestsAsync(Guid eventId);
}
