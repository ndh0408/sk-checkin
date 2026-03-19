using SKCheckin.Domain.Entities;

namespace SKCheckin.Domain.Interfaces;

public interface IGuestRepository : IRepository<Guest>
{
    Task<(IEnumerable<Guest> Items, int TotalCount)> GetByEventIdAsync(Guid eventId, int page, int pageSize, string? search = null, string? group = null, string? status = null);
    Task<Guest?> GetByQrTokenAsync(string qrToken);
    Task<Guest?> GetByInvitationCodeAsync(Guid eventId, string invitationCode);
    Task BulkInsertAsync(IEnumerable<Guest> guests);
    Task<Dictionary<string, int>> GetCheckinStatsAsync(Guid eventId);
}
