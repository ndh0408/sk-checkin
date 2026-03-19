using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SKCheckin.Domain.Common;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Interfaces;

namespace SKCheckin.Infrastructure.Data.Repositories;

public class UnitOfWork : IUnitOfWork
{
    private readonly AppDbContext _context;
    private IDbContextTransaction? _transaction;

    private IEventRepository? _events;
    private IGuestRepository? _guests;
    private ICheckinRepository? _checkins;
    private ITemplateRepository? _templates;
    private IAuditLogRepository? _auditLogs;
    private IRepository<Gate>? _gates;
    private IRepository<Device>? _devices;
    private IRepository<ExportJob>? _exportJobs;
    private IRepository<ExportJobItem>? _exportJobItems;
    private IRepository<User>? _users;
    private IEventUserRepository? _eventUsers;

    public UnitOfWork(AppDbContext context) => _context = context;

    public IEventRepository Events => _events ??= new EventRepository(_context);
    public IGuestRepository Guests => _guests ??= new GuestRepository(_context);
    public ICheckinRepository Checkins => _checkins ??= new CheckinRepository(_context);
    public ITemplateRepository Templates => _templates ??= new TemplateRepository(_context);
    public IAuditLogRepository AuditLogs => _auditLogs ??= new AuditLogRepository(_context);
    public IRepository<Gate> Gates => _gates ??= new Repository<Gate>(_context);
    public IRepository<Device> Devices => _devices ??= new Repository<Device>(_context);
    public IRepository<ExportJob> ExportJobs => _exportJobs ??= new Repository<ExportJob>(_context);
    public IRepository<ExportJobItem> ExportJobItems => _exportJobItems ??= new Repository<ExportJobItem>(_context);
    public IRepository<User> Users => _users ??= new Repository<User>(_context);
    public IEventUserRepository EventUsers => _eventUsers ??= new EventUserRepository(_context);

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => await _context.SaveChangesAsync(cancellationToken);

    public async Task BeginTransactionAsync(System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted)
        => _transaction = await _context.Database.BeginTransactionAsync(isolationLevel);

    public async Task CommitAsync()
    {
        if (_transaction != null)
        {
            await _transaction.CommitAsync();
            await _transaction.DisposeAsync();
            _transaction = null;
        }
    }

    public async Task RollbackAsync()
    {
        if (_transaction != null)
        {
            await _transaction.RollbackAsync();
            await _transaction.DisposeAsync();
            _transaction = null;
        }
    }

    public void Dispose()
    {
        _transaction?.Dispose();
        _context.Dispose();
    }
}
