namespace SKCheckin.Domain.Interfaces;

public interface IUnitOfWork : IDisposable
{
    IEventRepository Events { get; }
    IGuestRepository Guests { get; }
    ICheckinRepository Checkins { get; }
    IAuditLogRepository AuditLogs { get; }
    IRepository<Domain.Entities.Gate> Gates { get; }
    IRepository<Domain.Entities.Device> Devices { get; }
    IRepository<Domain.Entities.User> Users { get; }
    IRepository<Domain.Entities.GuestSeatAssignment> GuestSeats { get; }
    IEventUserRepository EventUsers { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    Task BeginTransactionAsync(System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted);
    Task CommitAsync();
    Task RollbackAsync();

    /// <summary>
    /// Runs <paramref name="action"/> inside a transaction with automatic retry on
    /// concurrency conflicts (DbUpdateConcurrencyException) and PostgreSQL serialization
    /// failures (SqlState 40001). The action must be idempotent — on retry, the change
    /// tracker is cleared and the action re-reads any entities it needs.
    /// SaveChanges + Commit are handled by the helper; the action only mutates entities.
    /// </summary>
    Task ExecuteInTransactionWithRetryAsync(
        Func<Task> action,
        int maxAttempts = 3,
        System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted);
}
