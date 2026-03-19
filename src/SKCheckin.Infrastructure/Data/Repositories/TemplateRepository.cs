using Microsoft.EntityFrameworkCore;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Interfaces;

namespace SKCheckin.Infrastructure.Data.Repositories;

public class TemplateRepository : Repository<Template>, ITemplateRepository
{
    public TemplateRepository(AppDbContext context) : base(context) { }

    public async Task<IEnumerable<Template>> GetByEventIdAsync(Guid eventId)
        => await _dbSet.Where(t => t.EventId == eventId || t.EventId == null).OrderByDescending(t => t.CreatedAt).ToListAsync();

    public async Task<Template?> GetWithMappingsAsync(Guid templateId)
        => await _dbSet.Include(t => t.Mappings).FirstOrDefaultAsync(t => t.Id == templateId);
}
