using Microsoft.EntityFrameworkCore;
using Moq;

namespace SKCheckin.Tests.Services;

/// <summary>
/// Helpers for creating testable IQueryable mocks from in-memory collections.
/// </summary>
public static class TestHelpers
{
    /// <summary>
    /// Returns an IQueryable that supports async EF Core operations from an empty collection.
    /// </summary>
    public static IQueryable<T> EmptyQueryable<T>() where T : class
        => FromList(new List<T>());

    /// <summary>
    /// Returns an IQueryable backed by an in-memory list that supports async EF Core operations.
    /// Uses EF InMemory provider for real async query support.
    /// </summary>
    public static IQueryable<T> FromList<T>(List<T> items) where T : class
    {
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        var context = new TestDbContext(options);
        var set = context.Set<T>();
        set.AddRange(items);
        context.SaveChanges();
        return set.AsQueryable();
    }
}

/// <summary>
/// Minimal DbContext for in-memory test queries.
/// Registers all domain entities so EF can track them.
/// </summary>
public class TestDbContext : DbContext
{
    public TestDbContext(DbContextOptions<TestDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Register domain entities for in-memory testing
        modelBuilder.Entity<SKCheckin.Domain.Entities.User>().HasKey(e => e.Id);
        modelBuilder.Entity<SKCheckin.Domain.Entities.Event>().HasKey(e => e.Id);
        modelBuilder.Entity<SKCheckin.Domain.Entities.Guest>().HasKey(e => e.Id);
        modelBuilder.Entity<SKCheckin.Domain.Entities.GuestSeatAssignment>().HasKey(e => e.Id);
        modelBuilder.Entity<SKCheckin.Domain.Entities.Checkin>().HasKey(e => e.Id);
        modelBuilder.Entity<SKCheckin.Domain.Entities.Gate>().HasKey(e => e.Id);
        modelBuilder.Entity<SKCheckin.Domain.Entities.EventUser>().HasKey(e => e.Id);

        // Ignore navigation properties to avoid requiring full schema
        modelBuilder.Entity<SKCheckin.Domain.Entities.User>().Ignore(e => e.RowVersion);
        modelBuilder.Entity<SKCheckin.Domain.Entities.Event>().Ignore(e => e.RowVersion);
        modelBuilder.Entity<SKCheckin.Domain.Entities.Event>().Ignore(e => e.Guests);
        modelBuilder.Entity<SKCheckin.Domain.Entities.Event>().Ignore(e => e.Gates);
        modelBuilder.Entity<SKCheckin.Domain.Entities.Event>().Ignore(e => e.Checkins);
        modelBuilder.Entity<SKCheckin.Domain.Entities.Event>().Ignore(e => e.EventUsers);
        modelBuilder.Entity<SKCheckin.Domain.Entities.Guest>().Ignore(e => e.RowVersion);
        modelBuilder.Entity<SKCheckin.Domain.Entities.Guest>().Ignore(e => e.Event);
        modelBuilder.Entity<SKCheckin.Domain.Entities.Guest>().Ignore(e => e.Checkins);
        modelBuilder.Entity<SKCheckin.Domain.Entities.Guest>().Ignore(e => e.SeatAssignments);
        modelBuilder.Entity<SKCheckin.Domain.Entities.GuestSeatAssignment>().Ignore(e => e.RowVersion);
        modelBuilder.Entity<SKCheckin.Domain.Entities.GuestSeatAssignment>().Ignore(e => e.Event);
        modelBuilder.Entity<SKCheckin.Domain.Entities.GuestSeatAssignment>().Ignore(e => e.Guest);
        modelBuilder.Entity<SKCheckin.Domain.Entities.Checkin>().Ignore(e => e.RowVersion);
        modelBuilder.Entity<SKCheckin.Domain.Entities.Checkin>().Ignore(e => e.Event);
        modelBuilder.Entity<SKCheckin.Domain.Entities.Checkin>().Ignore(e => e.Guest);
        modelBuilder.Entity<SKCheckin.Domain.Entities.Checkin>().Ignore(e => e.Gate);
        modelBuilder.Entity<SKCheckin.Domain.Entities.Checkin>().Ignore(e => e.Device);
        modelBuilder.Entity<SKCheckin.Domain.Entities.Gate>().Ignore(e => e.RowVersion);
        modelBuilder.Entity<SKCheckin.Domain.Entities.Gate>().Ignore(e => e.Event);
        modelBuilder.Entity<SKCheckin.Domain.Entities.EventUser>().Ignore(e => e.RowVersion);
        modelBuilder.Entity<SKCheckin.Domain.Entities.EventUser>().Ignore(e => e.Event);
        modelBuilder.Entity<SKCheckin.Domain.Entities.EventUser>().Ignore(e => e.User);
    }
}
