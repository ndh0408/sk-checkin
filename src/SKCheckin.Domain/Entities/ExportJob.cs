using SKCheckin.Domain.Common;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Domain.Entities;

public class ExportJob : BaseEntity
{
    public Guid EventId { get; set; }
    public Guid TemplateId { get; set; }
    public ExportFormat Format { get; set; } = ExportFormat.PNG;
    public ExportJobStatus Status { get; set; } = ExportJobStatus.Pending;
    public int TotalItems { get; set; }
    public int CompletedItems { get; set; }
    public int FailedItems { get; set; }
    public string? OutputPath { get; set; }
    public string? ZipFilePath { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? ErrorMessage { get; set; }
    public string? FileNamePattern { get; set; }

    // Navigation
    public Event Event { get; set; } = null!;
    public Template Template { get; set; } = null!;
    public ICollection<ExportJobItem> Items { get; set; } = new List<ExportJobItem>();
}
