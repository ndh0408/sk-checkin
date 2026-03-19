using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Export.DTOs;

namespace SKCheckin.Application.Features.Export;

public interface IExportService
{
    Task<Result<ExportJobDto>> StartExportAsync(ExportRequest request);
    Task<Result<ExportProgressDto>> GetJobStatusAsync(Guid jobId);
    Task<Result> CancelJobAsync(Guid jobId);
    Task<Result<List<ExportJobDto>>> GetJobsByEventAsync(Guid eventId);
    Task<Result<string>> GetDownloadPathAsync(Guid jobId);
}
