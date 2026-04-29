using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Domain.Common;
using SKCheckin.Domain.Entities;

namespace SKCheckin.Infrastructure.Data.Interceptors;

/// <summary>
/// Single source of truth for audit field population, soft-delete interception,
/// and audit log append-only enforcement. Runs on every SaveChanges (sync + async).
/// Services must not stamp CreatedBy/UpdatedBy/DeletedBy manually — this interceptor
/// pulls them from ICurrentUserService.
/// </summary>
public sealed class AuditingInterceptor : SaveChangesInterceptor
{
    private readonly ICurrentUserService _currentUser;

    public AuditingInterceptor(ICurrentUserService currentUser)
    {
        _currentUser = currentUser;
    }

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData, InterceptionResult<int> result)
    {
        ApplyAuditingAndSoftDelete(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ApplyAuditingAndSoftDelete(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void ApplyAuditingAndSoftDelete(DbContext? context)
    {
        if (context is null) return;

        // 1. Audit log is append-only — block any update or delete attempt.
        foreach (var entry in context.ChangeTracker.Entries<AuditLog>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException(
                    $"Audit log is append-only. Attempted {entry.State} on AuditLog {entry.Entity.Id} is forbidden.");
        }

        var now = DateTime.UtcNow;
        var who = _currentUser.UserName ?? "system";

        foreach (var entry in context.ChangeTracker.Entries<BaseEntity>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAt = now;
                    if (string.IsNullOrEmpty(entry.Entity.CreatedBy))
                        entry.Entity.CreatedBy = who;
                    break;

                case EntityState.Modified:
                    // Preserve CreatedAt/CreatedBy — they're set on Add only.
                    entry.Property(nameof(BaseEntity.CreatedAt)).IsModified = false;
                    entry.Property(nameof(BaseEntity.CreatedBy)).IsModified = false;
                    entry.Entity.UpdatedAt = now;
                    entry.Entity.UpdatedBy = who;
                    break;

                case EntityState.Deleted:
                    // Convert hard-delete to soft-delete: flip IsDeleted, stamp who/when.
                    entry.State = EntityState.Modified;
                    entry.Property(nameof(BaseEntity.CreatedAt)).IsModified = false;
                    entry.Property(nameof(BaseEntity.CreatedBy)).IsModified = false;
                    entry.Entity.IsDeleted = true;
                    entry.Entity.DeletedAt = now;
                    entry.Entity.DeletedBy = who;
                    break;
            }
        }
    }
}
