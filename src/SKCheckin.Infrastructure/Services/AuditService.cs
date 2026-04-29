using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Audit;
using SKCheckin.Domain.Interfaces;

namespace SKCheckin.Infrastructure.Services;

public class AuditService : IAuditService
{
    private readonly IUnitOfWork _uow;

    public AuditService(IUnitOfWork uow) => _uow = uow;

    public async Task<PagedResult<AuditLogDto>> GetAllAsync(
        int page = 1, int pageSize = 50,
        string? actionType = null, string? userName = null,
        DateTime? fromDate = null, DateTime? toDate = null,
        Guid? userId = null)
    {
        var (items, total) = await _uow.AuditLogs.GetAllAsync(page, pageSize, actionType, userName, fromDate, toDate, userId);
        var dtos = items.Select(log => new AuditLogDto(
            TimeZoneHelper.ToVietnamTime(log.Timestamp).ToString("dd/MM HH:mm:ss"),
            log.UserName,
            log.Action,
            MapActionName(log.Action),
            log.EventName ?? "-",
            log.Detail ?? log.NewValues ?? log.OldValues,
            log.IpAddress
        )).ToList();

        return PagedResult<AuditLogDto>.Ok(dtos, total, page, pageSize);
    }

    public async Task<Result<List<AuditLogDto>>> GetEntityHistoryAsync(string entityType, string entityId)
    {
        var logs = await _uow.AuditLogs.GetByEntityAsync(entityType, entityId);
        var dtos = logs.Select(log => new AuditLogDto(
            TimeZoneHelper.ToVietnamTime(log.Timestamp).ToString("dd/MM/yyyy HH:mm:ss"),
            log.UserName,
            log.Action,
            MapActionName(log.Action),
            log.EventName ?? "-",
            log.Detail ?? log.NewValues ?? log.OldValues,
            log.IpAddress
        )).ToList();

        return Result<List<AuditLogDto>>.Ok(dtos);
    }

    private static string MapActionName(string action) => action switch
    {
        "Login" => "Đăng nhập",
        "CreateGuest" => "Tạo khách",
        "UpdateGuest" => "Sửa khách",
        "DeleteGuest" => "Xóa khách",
        "UpdateSeat" => "Xếp ghế",
        "Checkin" => "Check-in",
        "ManualCheckin" => "Check-in thủ công",
        "UndoCheckin" => "Hoàn tác check-in",
        "WalkIn" => "Walk-in",
        "CancelGuest" => "Hủy khách",
        "BulkDelete" => "Xóa hàng loạt",
        "BulkCancel" => "Hủy hàng loạt",
        _ => action
    };
}
