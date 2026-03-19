using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Domain.Interfaces;

public interface IEventUserRepository : IRepository<EventUser>
{
    Task<EventUser?> GetByEventAndUserAsync(Guid eventId, Guid userId);
    Task<IEnumerable<EventUser>> GetByEventAsync(Guid eventId);
    Task<IEnumerable<EventUser>> GetByUserAsync(Guid userId);
    Task<bool> HasAccessAsync(Guid eventId, Guid userId);
}
