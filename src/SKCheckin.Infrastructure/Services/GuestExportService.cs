using System.IO.Compression;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Guests;
using SKCheckin.Domain.Interfaces;
using static SKCheckin.Application.Common.BusinessRules;

namespace SKCheckin.Infrastructure.Services;

public class GuestExportService : IGuestExportService
{
    private readonly IGuestService _guestService;
    private readonly IQrCodeService _qrService;
    private readonly IUnitOfWork _uow;

    public GuestExportService(IGuestService guestService, IQrCodeService qrService, IUnitOfWork uow)
    {
        _guestService = guestService;
        _qrService = qrService;
        _uow = uow;
    }

    public async Task<Result<byte[]>> ExportToExcelAsync(Guid eventId)
    {
        var batchSize = ExportBatchSize;
        var firstPage = await _guestService.GetByEventAsync(eventId, 1, 1);
        if (!firstPage.Success || firstPage.TotalCount == 0)
            return Result<byte[]>.Fail("Không có khách mời để xuất.");

        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("Guests");

        var headers = new[] { "Mã", "Họ tên", "Số vé", "Trạng thái", "Mã mời" };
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
                ws.Cell(row, 1).Value = g.GuestCode;
                ws.Cell(row, 2).Value = g.FullName;
                ws.Cell(row, 3).Value = g.SlotCount;
                ws.Cell(row, 4).Value = g.CheckinStatus.ToString();
                ws.Cell(row, 5).Value = g.InvitationCode;
                row++;
            }
        }

        ws.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return Result<byte[]>.Ok(stream.ToArray());
    }

    public async Task<Result<byte[]>> ExportQrZipAsync(Guid eventId)
    {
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
                    var safeName = g.FullName.Replace("/", "_").Replace("\\", "_").Replace(" ", "_");
                    var entry = archive.CreateEntry($"{safeName}_{g.GuestCode}.png", CompressionLevel.Fastest);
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

        return Result<byte[]>.Ok(zipStream.ToArray());
    }

    public async Task<Result<byte[]>> ExportCheckinReportAsync(Guid eventId)
    {
        var batchSize = ExportBatchSize;
        var firstPage = await _guestService.GetByEventAsync(eventId, 1, 1);
        if (!firstPage.Success || firstPage.TotalCount == 0)
            return Result<byte[]>.Fail("Không có khách mời để xuất báo cáo.");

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
                ws.Cell(row, 1).Value = g.GuestCode;
                ws.Cell(row, 2).Value = g.FullName;
                ws.Cell(row, 3).Value = g.GuestGroup ?? "";
                ws.Cell(row, 4).Value = g.SlotCount;
                var statusText = g.CheckinStatus switch
                {
                    Domain.Enums.CheckinStatus.CheckedIn => "Đã check-in",
                    Domain.Enums.CheckinStatus.Cancelled => "Đã hủy",
                    _ => "Chưa check-in"
                };
                ws.Cell(row, 5).Value = statusText;
                ws.Cell(row, 6).Value = g.CheckinTime.HasValue
                    ? Application.Common.TimeZoneHelper.ToVietnamTime(g.CheckinTime.Value).ToString("dd/MM/yyyy HH:mm:ss")
                    : "";
                ws.Cell(row, 7).Value = g.CheckinBy ?? "";
                ws.Cell(row, 8).Value = g.SeatNumber ?? "";
                ws.Cell(row, 9).Value = g.Notes ?? "";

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
        return Result<byte[]>.Ok(stream.ToArray());
    }
}
