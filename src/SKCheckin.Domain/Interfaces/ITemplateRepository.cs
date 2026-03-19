using SKCheckin.Domain.Entities;

namespace SKCheckin.Domain.Interfaces;

public interface ITemplateRepository : IRepository<Template>
{
    Task<IEnumerable<Template>> GetByEventIdAsync(Guid eventId);
    Task<Template?> GetWithMappingsAsync(Guid templateId);
}
