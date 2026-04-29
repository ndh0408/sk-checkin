using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using SKCheckin.Domain.Common;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Interfaces;

namespace SKCheckin.Infrastructure.Data.Repositories;

public class UnitOfWork : IUnitOfWork
{
    private readonly AppDbContext _context;
    private readonly ILogger<UnitOfWork> _logger;
    private IDbContextTransaction? _transaction;

    private IEventRepository? _events;
    private IGuestRepository? _guests;
    private ICheckinRepository? _checkins;
    private IAuditLogRepository? _auditLogs;
    private IRepository<Gate>? _gates;
    private IRepository<Device>? _devices;
    private IRepository<User>? _users;
    private IRepository<GuestSeatAssignment>? _guestSeats;
    private IEventUserRepository? _eventUsers;

    public UnitOfWork(AppDbContext context, ILogger<UnitOfWork> logger)
    {
        _context = context;
        _logger = logger;
    }

    public IEventRepository Events => _events ??= new EventRepository(_context);
    public IGuestRepository Guests => _guests ??= new GuestRepository(_context);
    public ICheckinRepository Checkins => _checkins ??= new CheckinRepository(_context);
    public IAuditLogRepository AuditLogs => _auditLogs ??= new AuditLogRepository(_context);
    public IRepository<Gate> Gates => _gates ??= new Repository<Gate>(_context);
    public IRepository<Device> Devices => _devices ??= new Repository<Device>(_context);
    public IRepository<User> Users => _users ??= new Repository<User>(_context);
    public IRepository<GuestSeatAssignment> GuestSeats => _guestSeats ??= new Repository<GuestSeatAssignment>(_context);
    public IEventUserRepository EventUsers => _eventUsers ??= new EventUserRepository(_context);

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => await _context.SaveChangesAsync(cancellationToken);

    public async Task BeginTransactionAsync(System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted)
        => _transaction = await _context.Database.BeginTransactionAsync(isolationLevel);

    public async Task ExecuteInTransactionWithRetryAsync(
        Func<Task> action,
        int maxAttempts = 3,
        System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted)
    {
        for (var attempt = 1; ; attempt++)
        {
            await BeginTransactionAsync(isolationLevel);
            try
            {
                await action();
                await _context.SaveChangesAsync();
                await CommitAsync();
                return;
            }
            catch (Exception ex) when (attempt < maxAttempts && IsTransientConflict(ex))
            {
                await RollbackAsync();
                ResetChangeTracker();
                _logger.LogWarning("Transient conflict on attempt {Attempt}/{Max}, retrying...", attempt, maxAttempts);
                await Task.Delay(50 * attempt);
            }
            catch
            {
                await RollbackAsync();
                throw;
            }
        }
    }

    private void ResetChangeTracker()
    {
        // Detach all tracked entities so the next attempt re-reads fresh from DB.
        foreach (var entry in _context.ChangeTracker.Entries().ToList())
            entry.State = EntityState.Detached;
    }

    // Walks the inner-exception chain — PostgreSQL serialization failure can bubble up wrapped
    // in DbUpdateException, DbUpdateConcurrencyException, or InvalidOperationException depending
    // on which EF Core code path trips first.
    private static bool IsTransientConflict(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
        {
            if (e is Npgsql.PostgresException pg && pg.SqlState == "40001") return true;
            if (e is DbUpdateConcurrencyException) return true;
        }
        return false;
    }

    public async Task CommitAsync()
    {
        if (_transaction == null) return;
        try
        {
            await _transaction.CommitAsync();
        }
        finally
        {
            await _transaction.DisposeAsync();
            _transaction = null;
        }
    }

    public async Task RollbackAsync()
    {
        if (_transaction == null) return;
        try
        {
            await _transaction.RollbackAsync();
        }
        finally
        {
            await _transaction.DisposeAsync();
            _transaction = null;
        }
    }

    public void Dispose()
    {
        if (_transaction != null)
        {
            try { _transaction.Rollback(); }
            catch (Exception ex) { _logger.LogWarning(ex, "Transaction rollback failed during dispose"); }
            _transaction.Dispose();
            _transaction = null;
        }
        _context.Dispose();
    }
}
