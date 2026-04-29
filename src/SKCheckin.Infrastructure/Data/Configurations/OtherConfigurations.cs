using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SKCheckin.Domain.Entities;

namespace SKCheckin.Infrastructure.Data.Configurations;

public class GateConfiguration : IEntityTypeConfiguration<Gate>
{
    public void Configure(EntityTypeBuilder<Gate> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.GateName).HasMaxLength(100).IsRequired();
        builder.Property(e => e.GateCode).HasMaxLength(50).IsRequired();
        builder.Property(e => e.Location).HasMaxLength(200);
        builder.HasIndex(e => new { e.EventId, e.GateCode }).IsUnique();
        builder.HasOne(e => e.Event).WithMany(ev => ev.Gates).HasForeignKey(e => e.EventId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class DeviceConfiguration : IEntityTypeConfiguration<Device>
{
    public void Configure(EntityTypeBuilder<Device> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.DeviceCode).HasMaxLength(100).IsRequired();
        builder.Property(e => e.DeviceName).HasMaxLength(200);
        builder.Property(e => e.UserAgent).HasMaxLength(500);
        builder.Property(e => e.IpAddress).HasMaxLength(50);
        builder.HasIndex(e => e.DeviceCode).IsUnique();
        builder.HasIndex(e => e.Status);
        builder.HasOne(e => e.LastUser).WithMany().HasForeignKey(e => e.LastUserId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class CheckinConfiguration : IEntityTypeConfiguration<Checkin>
{
    public void Configure(EntityTypeBuilder<Checkin> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.ScannedBy).HasMaxLength(200).IsRequired();
        builder.Property(e => e.QrData).HasMaxLength(2000).IsRequired();
        builder.Property(e => e.FailReason).HasMaxLength(500);
        builder.Property(e => e.IpAddress).HasMaxLength(50);
        builder.HasIndex(e => e.EventId);
        builder.HasIndex(e => e.GuestId);
        builder.HasIndex(e => e.ScannedAt);
        builder.HasIndex(e => new { e.EventId, e.ScannedAt });
        builder.HasIndex(e => e.IsValid);
        builder.HasIndex(e => new { e.EventId, e.IsValid, e.ScannedAt });
        // Partial unique index: at most one valid (IsValid=true, IsDeleted=false,
        // GuestId set) Checkin row per (EventId, GuestId). DB-level safety net so
        // duplicate-safety doesn't depend solely on app-level invariants + isolation
        // level; if a future code path skips MarkCheckedIn (or isolation is lowered
        // to ReadCommitted), the unique constraint catches it.
        builder.HasIndex(e => new { e.EventId, e.GuestId })
            .IsUnique()
            .HasFilter("\"IsValid\" = true AND \"GuestId\" IS NOT NULL")
            .HasDatabaseName("UX_Checkins_EventId_GuestId_Valid");
        builder.HasOne(e => e.Event).WithMany(ev => ev.Checkins).HasForeignKey(e => e.EventId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(e => e.Guest).WithMany(g => g.Checkins).HasForeignKey(e => e.GuestId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(e => e.Gate).WithMany().HasForeignKey(e => e.GateId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(e => e.Device).WithMany().HasForeignKey(e => e.DeviceId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class GuestSeatAssignmentConfiguration : IEntityTypeConfiguration<GuestSeatAssignment>
{
    public void Configure(EntityTypeBuilder<GuestSeatAssignment> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.SeatLabel).HasMaxLength(50).IsRequired();
        builder.Property(e => e.SeatOrder).IsRequired();

        builder.HasIndex(e => e.GuestId);
        builder.HasIndex(e => new { e.GuestId, e.SeatOrder });
        builder.HasIndex(e => new { e.EventId, e.SeatLabel })
            .IsUnique()
            .HasFilter("NOT \"IsDeleted\"")
            .HasDatabaseName("UX_GuestSeatAssignments_EventId_SeatLabel");

        builder.HasOne(e => e.Event)
            .WithMany()
            .HasForeignKey(e => e.EventId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(e => e.Guest)
            .WithMany(g => g.SeatAssignments)
            .HasForeignKey(e => e.GuestId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class EventUserConfiguration : IEntityTypeConfiguration<EventUser>
{
    public void Configure(EntityTypeBuilder<EventUser> builder)
    {
        builder.HasKey(e => e.Id);
        builder.HasIndex(e => new { e.EventId, e.UserId }).IsUnique();
        builder.HasOne(e => e.Event).WithMany(ev => ev.EventUsers).HasForeignKey(e => e.EventId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(e => e.User).WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.UserName).HasMaxLength(200);
        builder.Property(e => e.Action).HasMaxLength(200).IsRequired();
        builder.Property(e => e.EntityType).HasMaxLength(100);
        builder.Property(e => e.EntityId).HasMaxLength(100);
        builder.Property(e => e.EventName).HasMaxLength(200);
        builder.Property(e => e.Detail).HasMaxLength(2000);
        builder.Property(e => e.OldValues).HasMaxLength(4000);
        builder.Property(e => e.NewValues).HasMaxLength(4000);
        builder.Property(e => e.IpAddress).HasMaxLength(50);
        builder.Property(e => e.UserAgent).HasMaxLength(500);
        builder.HasIndex(e => new { e.EntityType, e.EntityId });
        builder.HasIndex(e => e.UserId);
        builder.HasIndex(e => e.Timestamp);
        builder.HasIndex(e => e.EventId);
        builder.HasIndex(e => e.Action);
    }
}
