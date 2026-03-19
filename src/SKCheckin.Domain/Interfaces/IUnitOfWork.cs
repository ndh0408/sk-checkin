namespace SKCheckin.Domain.Interfaces;

public interface IUnitOfWork : IDisposable
{
    IEventRepository Events { get; }
    IGuestRepository Guests { get; }
    ICheckinRepository Checkins { get; }
    ITemplateRepository Templates { get; }
    IAuditLogRepository AuditLogs { get; }
    IRepository<Domain.Entities.Gate> Gates { get; }
    IRepository<Domain.Entities.Device> Devices { get; }
    IRepository<Domain.Entities.ExportJob> ExportJobs { get; }
    IRepository<Domain.Entities.ExportJobItem> ExportJobItems { get; }
    IRepository<Domain.Entities.User> Users { get; }
    IEventUserRepository EventUsers { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    Task BeginTransactionAsync(System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted);
    Task CommitAsync();
    Task RollbackAsync();
}
