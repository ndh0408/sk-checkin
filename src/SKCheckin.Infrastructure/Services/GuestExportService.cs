using System.IO.Compression;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Guests;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Interfaces;
using static SKCheckin.Application.Common.BusinessRules;

namespace SKCheckin.Infrastructure.Services;

/// <summary>
/// Excel + ZIP exports of guest data. Three properties matter:
///   1. Authorization is re-checked at the service layer (defense-in-depth on top of
///      the controller's EventAccessFilter).
///   2. Every string written into a cell is run through <see cref="CsvSafe.Sanitize"/>
///      so guest-supplied content cannot land formula-injection payloads (=HYPERLINK,
///      DDE, cmd|).
///   3. Total row count is capped at MaxGuestsPerExport to prevent unbounded
///      MemoryStream allocations.
/// Audit logs are written for every successful export (Action=ExportGuests etc.) so
/// bulk exfiltration shows up in the audit feed.
/// </summary>
public class GuestExportService : IGuestExportService
{
    private readonly IGuestService _guestService;
    private readonly IQrCodeService _qrService;
    private readonly IUnitOfWork _uow;
    private readonly IEventAuthorizationService _eventAuth;
    private readonly ICurrentUserService _currentUser;
    private readonly ILogger<GuestExportService> _logger;

    public GuestExportService(
        IGuestService guestService,
        IQrCodeService qrService,
        IUnitOfWork uow,
        IEventAuthorizationService eventAuth,
        ICurrentUserService currentUser,
        ILogger<GuestExportService> logger)
    {
        _guestService = guestService;
        _qrService = qrService;
        _uow = uow;
        _eventAuth = eventAuth;
        _currentUser = currentUser;
        _logger = logger;
    }

    public async Task<Result<byte[]>> ExportToExcelAsync(Guid eventId)
    {
        if (!await _eventAuth.CanAccessEventAsync(eventId))
            return Result<byte[]>.Fail(Msg.NoPermission);

        var batchSize = ExportBatchSize;
        var firstPage = await _guestService.GetByEventAsync(eventId, 1, 1);
        if (!firstPage.Success || firstPage.TotalCount == 0)
            return Result<byte[]>.Fail("Không có khách mời để xuất.");

        if (firstPage.TotalCount > MaxGuestsPerExport)
            return Result<byte[]>.Fail($"Sự kiện có {firstPage.TotalCount} khách. Vượt giới hạn xuất ({MaxGuestsPerExport}). Liên hệ quản trị viên.");

        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("Guests");

        var headers = new[] { "Mã", "Họ tên", "Số vé", "Trạng thái" };
        for (int i = 0; i < headers.Length; i++)
            ws.Cell(1, i + 1).Value = headers[i];

        int row = 2;
        var totalPages = (int)Math.Ceiling((double)firstPage.TotalCount / batchSize);
        for (int page = 1; page <= totalPages; page++)
        {
            var result = await _guestService.GetByEventAsync(eventId, page, batchSize);
            if (!result.Success || result.Data == null) break;

            foreach (var g in result.Data)
            {
                ws.Cell(row, 1).SetValue(CsvSafe.Sanitize(g.GuestCode));
                ws.Cell(row, 2).SetValue(CsvSafe.Sanitize(g.FullName));
                ws.Cell(row, 3).Value = g.SlotCount;
                ws.Cell(row, 4).SetValue(g.CheckinStatus.ToString());
                row++;
            }
        }

        ws.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        await WriteExportAuditAsync(eventId, "ExportGuests", $"Xuất Excel {firstPage.TotalCount} khách");
        return Result<byte[]>.Ok(stream.ToArray());
    }

    public async Task<Result<byte[]>> ExportQrZipAsync(Guid eventId)
    {
        if (!await _eventAuth.CanAccessEventAsync(eventId))
            return Result<byte[]>.Fail(Msg.NoPermission);

        var totalGuests = await _uow.Guests.ReadOnlyQuery()
            .CountAsync(g => g.EventId == eventId && !string.IsNullOrEmpty(g.QrToken));
        if (totalGuests > MaxGuestsPerExport)
            return Result<byte[]>.Fail($"Sự kiện có {totalGuests} mã QR. Vượt giới hạn xuất ({MaxGuestsPerExport}). Liên hệ quản trị viên.");

        var batchSize = ExportBatchSize;
        using var zipStream = new MemoryStream();
        var guestCount = 0;

        using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create, true))
        {
            int skip = 0;
            while (true)
            {
                var guests = await _uow.Guests.ReadOnlyQuery()
                    .Where(g => g.EventId == eventId && !string.IsNullOrEmpty(g.QrToken))
                    .OrderBy(g => g.FullName)
                    .Skip(skip).Take(batchSize)
                    .Select(g => new { g.FullName, g.GuestCode, g.QrToken })
                    .ToListAsync();

                if (guests.Count == 0) break;

                foreach (var g in guests)
                {
                    var qrBytes = _qrService.GenerateQrImage(g.QrToken!);
                    // Only the GuestCode in the filename — guest names can contain RTL
                    // override / Windows-reserved chars and would create extraction-time
                    // confusion. GuestCode is a safe ASCII slug.
                    var entry = archive.CreateEntry($"{g.GuestCode}.png", CompressionLevel.Fastest);
                    using var entryStream = entry.Open();
                    await entryStream.WriteAsync(qrBytes);
                    guestCount++;
                }

                skip += batchSize;
                if (guests.Count < batchSize) break;
            }
        }

        if (guestCount == 0)
            return Result<byte[]>.Fail("Không có khách mời có mã QR để tải.");

        await WriteExportAuditAsync(eventId, "ExportQrZip", $"Xuất ZIP {guestCount} mã QR");
        return Result<byte[]>.Ok(zipStream.ToArray());
    }

    public async Task<Result<byte[]>> ExportCheckinReportAsync(Guid eventId)
    {
        if (!await _eventAuth.CanAccessEventAsync(eventId))
            return Result<byte[]>.Fail(Msg.NoPermission);

        var batchSize = ExportBatchSize;
        var firstPage = await _guestService.GetByEventAsync(eventId, 1, 1);
        if (!firstPage.Success || firstPage.TotalCount == 0)
            return Result<byte[]>.Fail("Không có khách mời để xuất báo cáo.");

        if (firstPage.TotalCount > MaxGuestsPerExport)
            return Result<byte[]>.Fail($"Sự kiện có {firstPage.TotalCount} khách. Vượt giới hạn xuất ({MaxGuestsPerExport}).");

        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("Checkin Report");

        var headers = new[] { "Mã", "Họ tên", "Nhóm", "Số vé", "Trạng thái", "Thời gian check-in", "Check-in bởi", "Ghế", "Ghi chú" };
        for (int i = 0; i < headers.Length; i++)
        {
            ws.Cell(1, i + 1).Value = headers[i];
            ws.Cell(1, i + 1).Style.Font.Bold = true;
            ws.Cell(1, i + 1).Style.Fill.BackgroundColor = XLColor.LightGray;
        }

        int row = 2;
        int checkedIn = 0, notCheckedIn = 0, cancelled = 0;
        var totalPages = (int)Math.Ceiling((double)firstPage.TotalCount / batchSize);

        for (int page = 1; page <= totalPages; page++)
        {
            var result = await _guestService.GetByEventAsync(eventId, page, batchSize);
            if (!result.Success || result.Data == null) break;

            foreach (var g in result.Data)
            {
                ws.Cell(row, 1).SetValue(CsvSafe.Sanitize(g.GuestCode));
                ws.Cell(row, 2).SetValue(CsvSafe.Sanitize(g.FullName));
                ws.Cell(row, 3).SetValue(CsvSafe.Sanitize(g.GuestGroup ?? ""));
                ws.Cell(row, 4).Value = g.SlotCount;
                var statusText = g.CheckinStatus switch
                {
                    Domain.Enums.CheckinStatus.CheckedIn => "Đã check-in",
                    Domain.Enums.CheckinStatus.Cancelled => "Đã hủy",
                    _ => "Chưa check-in"
                };
                ws.Cell(row, 5).SetValue(statusText);
                ws.Cell(row, 6).SetValue(g.CheckinTime.HasValue
                    ? Application.Common.TimeZoneHelper.ToVietnamTime(g.CheckinTime.Value).ToString("dd/MM/yyyy HH:mm:ss")
                    : "");
                ws.Cell(row, 7).SetValue(CsvSafe.Sanitize(g.CheckinBy ?? ""));
                ws.Cell(row, 8).SetValue(CsvSafe.Sanitize(g.SeatNumber ?? ""));
                ws.Cell(row, 9).SetValue(CsvSafe.Sanitize(g.Notes ?? ""));

                if (g.CheckinStatus == Domain.Enums.CheckinStatus.CheckedIn) checkedIn++;
                else if (g.CheckinStatus == Domain.Enums.CheckinStatus.Cancelled) cancelled++;
                else notCheckedIn++;

                row++;
            }
        }

        // Summary sheet
        var summary = workbook.Worksheets.Add("Tóm tắt");
        summary.Cell(1, 1).Value = "Tổng khách mời"; summary.Cell(1, 2).Value = firstPage.TotalCount;
        summary.Cell(2, 1).Value = "Đã check-in"; summary.Cell(2, 2).Value = checkedIn;
        summary.Cell(3, 1).Value = "Chưa check-in"; summary.Cell(3, 2).Value = notCheckedIn;
        summary.Cell(4, 1).Value = "Đã hủy"; summary.Cell(4, 2).Value = cancelled;
        summary.Cell(5, 1).Value = "Tỷ lệ check-in";
        summary.Cell(5, 2).Value = firstPage.TotalCount > 0 ? Math.Round((double)checkedIn / firstPage.TotalCount * 100, 1) + "%" : "0%";
        summary.Column(1).Style.Font.Bold = true;
        summary.Columns().AdjustToContents();

        ws.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        await WriteExportAuditAsync(eventId, "ExportCheckinReport", $"Xuất báo cáo check-in {firstPage.TotalCount} khách");
        return Result<byte[]>.Ok(stream.ToArray());
    }

    private async Task WriteExportAuditAsync(Guid eventId, string action, string detail)
    {
        try
        {
            var ev = await _uow.Events.GetByIdAsync(eventId);
            await _uow.AuditLogs.LogAsync(new AuditLog
            {
                UserId = _currentUser.UserId,
                UserName = _currentUser.UserName,
                Action = action,
                EntityType = "Event",
                EntityId = eventId.ToString(),
                EventId = eventId,
                EventName = ev?.EventName,
                Detail = detail,
                IpAddress = _currentUser.IpAddress
            });
            await _uow.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            // Audit failure must not block the user-visible result; export succeeded.
            _logger.LogWarning(ex, "Failed to write export audit row for {EventId}/{Action}", eventId, action);
        }
    }
}
