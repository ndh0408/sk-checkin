using SKCheckin.Domain.Common;

namespace SKCheckin.Domain.Entities;

public class Template : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public string? PreviewImagePath { get; set; }
    public Guid? EventId { get; set; }
    public int Version { get; set; } = 1;
    public bool IsActive { get; set; } = true;

    // Navigation
    public Event? Event { get; set; }
    public ICollection<TemplateMapping> Mappings { get; set; } = new List<TemplateMapping>();
}
