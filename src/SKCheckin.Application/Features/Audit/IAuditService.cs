using SKCheckin.Application.Common;

namespace SKCheckin.Application.Features.Audit;

public interface IAuditService
{
    Task<PagedResult<AuditLogDto>> GetAllAsync(
        int page = 1, int pageSize = 50,
        string? actionType = null, string? userName = null,
        DateTime? fromDate = null, DateTime? toDate = null,
        Guid? userId = null);
    Task<Result<List<AuditLogDto>>> GetEntityHistoryAsync(string entityType, string entityId);
}

public record AuditLogDto(
    string Timestamp, string? UserName, string Action,
    string ActionName, string EventName, string? Detail, string? IpAddress
);
