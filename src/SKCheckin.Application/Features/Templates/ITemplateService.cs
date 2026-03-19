using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Templates.DTOs;

namespace SKCheckin.Application.Features.Templates;

public interface ITemplateService
{
    Task<Result<List<TemplateListDto>>> GetAllAsync(Guid? eventId = null);
    Task<Result<TemplateDto>> GetByIdAsync(Guid id);
    Task<Result<TemplateDto>> UploadAsync(Stream fileStream, string fileName, UploadTemplateRequest request);
    Task<Result> DeleteAsync(Guid id);
    Task<Result<List<TemplateMappingDto>>> GetMappingsAsync(Guid templateId);
    Task<Result> SaveMappingsAsync(SaveMappingsRequest request);
}
