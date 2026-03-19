using SKCheckin.Domain.Entities;

namespace SKCheckin.Domain.Interfaces;

public interface IAuditLogRepository
{
    Task LogAsync(AuditLog log);
    Task<IEnumerable<AuditLog>> GetByEntityAsync(string entityType, string entityId);
    Task<(IEnumerable<AuditLog> Items, int TotalCount)> GetByUserAsync(Guid userId, int page, int pageSize);
}
