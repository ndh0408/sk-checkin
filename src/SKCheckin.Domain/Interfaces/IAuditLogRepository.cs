using SKCheckin.Domain.Entities;

namespace SKCheckin.Domain.Interfaces;

public interface IAuditLogRepository
{
    Task LogAsync(AuditLog log);
    Task<IEnumerable<AuditLog>> GetByEntityAsync(string entityType, string entityId);
    Task<(IEnumerable<AuditLog> Items, int TotalCount)> GetByUserAsync(Guid userId, int page, int pageSize);
    Task<(IEnumerable<AuditLog> Items, int TotalCount)> GetAllAsync(
        int page, int pageSize,
        string? action = null, string? userName = null,
        DateTime? fromDate = null, DateTime? toDate = null,
        Guid? userId = null);
    Task<int> DeleteOlderThanAsync(DateTime cutoff, CancellationToken ct = default);
}
