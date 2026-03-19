using SKCheckin.Domain.Enums;

namespace SKCheckin.Application.Features.Templates.DTOs;

/// <summary>Public DTO — no internal file paths exposed.</summary>
public record TemplateListDto(
    Guid Id, string Name, string? Description,
    string OriginalFileName, long FileSize,
    Guid? EventId, int Version, bool IsActive, DateTime CreatedAt
);

/// <summary>Internal DTO — includes FilePath for server-side use only.</summary>
public record TemplateDto(
    Guid Id, string Name, string? Description,
    string FileName, string OriginalFileName,
    string FilePath, long FileSize,
    string? PreviewImagePath, Guid? EventId,
    int Version, bool IsActive, DateTime CreatedAt
);

public record UploadTemplateRequest(string Name, string? Description, Guid? EventId);

public record TemplateMappingDto(
    Guid? Id, Guid TemplateId, string FieldKey,
    string? LayerName, MappingMode MappingMode,
    double? PositionX, double? PositionY,
    double? Width, double? Height,
    double? FontSize, string? FontFamily, string? FontColor,
    FieldAlignment? Alignment, double? Opacity,
    double? Rotation, int? ZIndex,
    bool IsRequired, string? DefaultValue, string? Notes
);

public record SaveMappingsRequest(Guid TemplateId, List<TemplateMappingDto> Mappings);
