using SKCheckin.Domain.Common;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Domain.Entities;

public class ExportJobItem : BaseEntity
{
    public Guid ExportJobId { get; set; }
    public Guid GuestId { get; set; }
    public ExportJobStatus Status { get; set; } = ExportJobStatus.Pending;
    public string? OutputFileName { get; set; }
    public string? OutputFilePath { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime? ProcessedAt { get; set; }

    // Navigation
    public ExportJob ExportJob { get; set; } = null!;
    public Guest Guest { get; set; } = null!;
}
