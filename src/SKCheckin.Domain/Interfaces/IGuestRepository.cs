using SKCheckin.Domain.Common;
using SKCheckin.Domain.Entities;

namespace SKCheckin.Domain.Interfaces;

public interface IGuestRepository : IRepository<Guest>
{
    /// <summary>
    /// Paged guest list projected to GuestListItem (no QrToken, no audit cruft).
    /// Use this for the guest table UI; never project the full entity.
    /// </summary>
    Task<(List<GuestListItem> Items, int TotalCount)> GetListByEventIdAsync(
        Guid eventId, int page, int pageSize,
        string? search = null, string? group = null, string? status = null,
        string? sortBy = null, bool sortDesc = false,
        DateTime? checkinFrom = null, DateTime? checkinTo = null);

    Task<Guest?> GetByQrTokenAsync(string qrToken);
    Task<Guest?> GetByInvitationCodeAsync(Guid eventId, string invitationCode);
    Task BulkInsertAsync(IEnumerable<Guest> guests);
    Task<GuestStats> GetCheckinStatsAsync(Guid eventId);
}
