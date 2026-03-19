using SKCheckin.Domain.Common;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Domain.Entities;

public class TemplateMapping : BaseEntity
{
    public Guid TemplateId { get; set; }
    public string FieldKey { get; set; } = string.Empty;
    public string? LayerName { get; set; }
    public MappingMode MappingMode { get; set; } = MappingMode.LayerMapping;
    public double? PositionX { get; set; }
    public double? PositionY { get; set; }
    public double? Width { get; set; }
    public double? Height { get; set; }
    public double? FontSize { get; set; }
    public string? FontFamily { get; set; }
    public string? FontColor { get; set; }
    public FieldAlignment? Alignment { get; set; }
    public double? Opacity { get; set; }
    public double? Rotation { get; set; }
    public int? ZIndex { get; set; }
    public bool IsRequired { get; set; }
    public string? DefaultValue { get; set; }
    public string? Notes { get; set; }

    // Navigation
    public Template Template { get; set; } = null!;
}
