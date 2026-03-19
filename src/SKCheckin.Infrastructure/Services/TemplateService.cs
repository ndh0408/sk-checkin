using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Templates;
using SKCheckin.Application.Features.Templates.DTOs;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Interfaces;

namespace SKCheckin.Infrastructure.Services;

public class TemplateService : ITemplateService
{
    private readonly IUnitOfWork _uow;
    private readonly IFileStorageService _fileService;
    private readonly ICurrentUserService _currentUser;
    private readonly ILogger<TemplateService> _logger;

    public TemplateService(IUnitOfWork uow, IFileStorageService fileService, ICurrentUserService currentUser, ILogger<TemplateService> logger)
    {
        _uow = uow;
        _fileService = fileService;
        _currentUser = currentUser;
        _logger = logger;
    }

    public async Task<Result<List<TemplateListDto>>> GetAllAsync(Guid? eventId = null)
    {
        var query = _uow.Templates.Query();
        if (eventId.HasValue)
            query = query.Where(t => t.EventId == eventId || t.EventId == null);

        var templates = await query.OrderByDescending(t => t.CreatedAt).ToListAsync();
        return Result<List<TemplateListDto>>.Ok(templates.Select(MapToListDto).ToList());
    }

    public async Task<Result<TemplateDto>> GetByIdAsync(Guid id)
    {
        var t = await _uow.Templates.GetByIdAsync(id);
        if (t == null) return Result<TemplateDto>.Fail("Template not found.");
        return Result<TemplateDto>.Ok(MapToDto(t));
    }

    public async Task<Result<TemplateDto>> UploadAsync(Stream fileStream, string fileName, UploadTemplateRequest request)
    {
        var savedPath = await _fileService.SaveFileAsync(fileStream, fileName, "templates");

        var template = new Template
        {
            Name = request.Name,
            Description = request.Description,
            FileName = Path.GetFileName(savedPath),
            OriginalFileName = fileName,
            FilePath = savedPath,
            FileSize = fileStream.Length,
            EventId = request.EventId,
            CreatedBy = _currentUser.UserName
        };

        await _uow.Templates.AddAsync(template);
        await _uow.SaveChangesAsync();

        _logger.LogInformation("Template {Name} uploaded by {User}", request.Name, _currentUser.UserName);
        return Result<TemplateDto>.Ok(MapToDto(template));
    }

    public async Task<Result> DeleteAsync(Guid id)
    {
        var t = await _uow.Templates.GetByIdAsync(id);
        if (t == null) return Result.Fail("Template not found.");

        await _fileService.DeleteFileAsync(t.FilePath);
        await _uow.Templates.SoftDeleteAsync(id);
        await _uow.SaveChangesAsync();
        return Result.Ok("Template deleted.");
    }

    public async Task<Result<List<TemplateMappingDto>>> GetMappingsAsync(Guid templateId)
    {
        var template = await _uow.Templates.GetWithMappingsAsync(templateId);
        if (template == null) return Result<List<TemplateMappingDto>>.Fail("Template not found.");

        var mappings = template.Mappings.Select(m => new TemplateMappingDto(
            m.Id, m.TemplateId, m.FieldKey, m.LayerName, m.MappingMode,
            m.PositionX, m.PositionY, m.Width, m.Height,
            m.FontSize, m.FontFamily, m.FontColor,
            m.Alignment, m.Opacity, m.Rotation, m.ZIndex,
            m.IsRequired, m.DefaultValue, m.Notes
        )).ToList();

        return Result<List<TemplateMappingDto>>.Ok(mappings);
    }

    public async Task<Result> SaveMappingsAsync(SaveMappingsRequest request)
    {
        var template = await _uow.Templates.GetWithMappingsAsync(request.TemplateId);
        if (template == null) return Result.Fail("Template not found.");

        // Remove existing mappings
        foreach (var existing in template.Mappings.ToList())
            await _uow.SaveChangesAsync(); // Ensure tracking

        // Clear and re-add
        var context = _uow as IDisposable; // Access through EF
        template.Mappings.Clear();

        foreach (var dto in request.Mappings)
        {
            template.Mappings.Add(new TemplateMapping
            {
                TemplateId = request.TemplateId,
                FieldKey = dto.FieldKey,
                LayerName = dto.LayerName,
                MappingMode = dto.MappingMode,
                PositionX = dto.PositionX,
                PositionY = dto.PositionY,
                Width = dto.Width,
                Height = dto.Height,
                FontSize = dto.FontSize,
                FontFamily = dto.FontFamily,
                FontColor = dto.FontColor,
                Alignment = dto.Alignment,
                Opacity = dto.Opacity,
                Rotation = dto.Rotation,
                ZIndex = dto.ZIndex,
                IsRequired = dto.IsRequired,
                DefaultValue = dto.DefaultValue,
                Notes = dto.Notes,
                CreatedBy = _currentUser.UserName
            });
        }

        await _uow.Templates.UpdateAsync(template);
        await _uow.SaveChangesAsync();

        return Result.Ok("Mappings saved.");
    }

    private static TemplateDto MapToDto(Template t) => new(
        t.Id, t.Name, t.Description, t.FileName, t.OriginalFileName,
        t.FilePath, t.FileSize, t.PreviewImagePath, t.EventId,
        t.Version, t.IsActive, t.CreatedAt
    );

    private static TemplateListDto MapToListDto(Template t) => new(
        t.Id, t.Name, t.Description, t.OriginalFileName, t.FileSize,
        t.EventId, t.Version, t.IsActive, t.CreatedAt
    );
}
