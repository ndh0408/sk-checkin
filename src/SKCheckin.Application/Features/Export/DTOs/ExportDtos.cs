using SKCheckin.Domain.Enums;

namespace SKCheckin.Application.Features.Export.DTOs;

public record ExportRequest(
    Guid EventId, Guid TemplateId,
    List<Guid>? GuestIds,
    ExportFormat Format = ExportFormat.PNG,
    string? FileNamePattern = null
);

public record ExportJobDto(
    Guid Id, Guid EventId, Guid TemplateId,
    ExportFormat Format, ExportJobStatus Status,
    int TotalItems, int CompletedItems, int FailedItems,
    string? OutputPath, string? ZipFilePath,
    DateTime? StartedAt, DateTime? CompletedAt,
    string? ErrorMessage, DateTime CreatedAt
);

public record ExportProgressDto(
    Guid JobId, ExportJobStatus Status,
    int TotalItems, int CompletedItems, int FailedItems,
    double Percentage
);
