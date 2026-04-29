using Microsoft.EntityFrameworkCore;
using SKCheckin.Domain.Common;
using SKCheckin.Domain.Entities;

namespace SKCheckin.Infrastructure.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Event> Events => Set<Event>();
    public DbSet<Guest> Guests => Set<Guest>();
    public DbSet<Gate> Gates => Set<Gate>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<Checkin> Checkins => Set<Checkin>();
    public DbSet<GuestSeatAssignment> GuestSeatAssignments => Set<GuestSeatAssignment>();
    public DbSet<EventUser> EventUsers => Set<EventUser>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Apply BaseEntity conventions: soft-delete filter, xmin concurrency token, audit field length.
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (!typeof(BaseEntity).IsAssignableFrom(entityType.ClrType)) continue;

            // Soft-delete filter.
            var parameter = System.Linq.Expressions.Expression.Parameter(entityType.ClrType, "e");
            var prop = System.Linq.Expressions.Expression.Property(parameter, nameof(BaseEntity.IsDeleted));
            var notDeleted = System.Linq.Expressions.Expression.Not(prop);
            var lambda = System.Linq.Expressions.Expression.Lambda(notDeleted, parameter);
            modelBuilder.Entity(entityType.ClrType).HasQueryFilter(lambda);

            // xmin concurrency token (PostgreSQL system column).
            modelBuilder.Entity(entityType.ClrType)
                .Property(nameof(BaseEntity.RowVersion))
                .IsRowVersion();

            modelBuilder.Entity(entityType.ClrType)
                .Property(nameof(BaseEntity.CreatedBy))
                .HasMaxLength(200);
            modelBuilder.Entity(entityType.ClrType)
                .Property(nameof(BaseEntity.UpdatedBy))
                .HasMaxLength(200);
            modelBuilder.Entity(entityType.ClrType)
                .Property(nameof(BaseEntity.DeletedBy))
                .HasMaxLength(200);
        }
    }

    public override int SaveChanges() => throw new NotSupportedException(
        "Synchronous SaveChanges is disabled. Call SaveChangesAsync to ensure interceptors run on the async path.");

    public override int SaveChanges(bool acceptAllChangesOnSuccess) => throw new NotSupportedException(
        "Synchronous SaveChanges is disabled. Call SaveChangesAsync to ensure interceptors run on the async path.");
}
