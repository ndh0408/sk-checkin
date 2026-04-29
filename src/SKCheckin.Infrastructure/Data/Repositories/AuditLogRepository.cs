using Microsoft.EntityFrameworkCore;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Interfaces;

namespace SKCheckin.Infrastructure.Data.Repositories;

public class AuditLogRepository : IAuditLogRepository
{
    private readonly AppDbContext _context;

    public AuditLogRepository(AppDbContext context) => _context = context;

    public async Task LogAsync(AuditLog log)
    {
        await _context.AuditLogs.AddAsync(log);
    }

    public async Task<IEnumerable<AuditLog>> GetByEntityAsync(string entityType, string entityId)
        => await _context.AuditLogs
            .Where(a => a.EntityType == entityType && a.EntityId == entityId)
            .OrderByDescending(a => a.Timestamp).ToListAsync();

    public async Task<(IEnumerable<AuditLog> Items, int TotalCount)> GetByUserAsync(Guid userId, int page, int pageSize)
    {
        var query = _context.AuditLogs.Where(a => a.UserId == userId);
        var total = await query.CountAsync();
        var items = await query.OrderByDescending(a => a.Timestamp)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return (items, total);
    }

    public async Task<(IEnumerable<AuditLog> Items, int TotalCount)> GetAllAsync(
        int page, int pageSize,
        string? action = null, string? userName = null,
        DateTime? fromDate = null, DateTime? toDate = null,
        Guid? userId = null)
    {
        var query = _context.AuditLogs.AsQueryable();
        if (!string.IsNullOrEmpty(action))
            query = query.Where(a => a.Action == action);
        if (!string.IsNullOrEmpty(userName))
            query = query.Where(a => a.UserName != null && a.UserName.Contains(userName));
        if (userId.HasValue)
            query = query.Where(a => a.UserId == userId.Value);
        if (fromDate.HasValue)
            query = query.Where(a => a.Timestamp >= fromDate.Value);
        if (toDate.HasValue)
            query = query.Where(a => a.Timestamp <= toDate.Value);
        var total = await query.CountAsync();
        var items = await query.OrderByDescending(a => a.Timestamp)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return (items, total);
    }

    /// <summary>
    /// Delete audit logs older than the retention cutoff (bulk hard delete — audit rows are
    /// intentionally NOT soft-deleted because the table is append-only and grows forever
    /// without a cleanup job). Returns row count deleted.
    /// </summary>
    public async Task<int> DeleteOlderThanAsync(DateTime cutoff, CancellationToken ct = default)
    {
        return await _context.AuditLogs
            .Where(a => a.Timestamp < cutoff)
            .ExecuteDeleteAsync(ct);
    }
}
