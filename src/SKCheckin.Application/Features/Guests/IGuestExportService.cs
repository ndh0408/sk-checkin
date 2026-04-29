using SKCheckin.Application.Common;

namespace SKCheckin.Application.Features.Guests;

public interface IGuestExportService
{
    Task<Result<byte[]>> ExportToExcelAsync(Guid eventId);
    Task<Result<byte[]>> ExportQrZipAsync(Guid eventId);
    Task<Result<byte[]>> ExportCheckinReportAsync(Guid eventId);
}
