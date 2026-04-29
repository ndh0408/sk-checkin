using SKCheckin.Domain.Common;
using SKCheckin.Domain.Entities;

namespace SKCheckin.Domain.Interfaces;

public interface ICheckinRepository : IRepository<Checkin>
{
    Task<IEnumerable<Checkin>> GetRecentByEventAsync(Guid eventId, int count = 20);
    Task<CheckinAggregateStats> GetStatsByEventAsync(Guid eventId);
}
