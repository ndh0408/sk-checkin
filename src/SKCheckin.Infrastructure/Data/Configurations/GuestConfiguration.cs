using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SKCheckin.Domain.Entities;

namespace SKCheckin.Infrastructure.Data.Configurations;

public class GuestConfiguration : IEntityTypeConfiguration<Guest>
{
    public void Configure(EntityTypeBuilder<Guest> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.GuestCode).HasMaxLength(50).IsRequired();
        builder.Property(e => e.FullName).HasMaxLength(200).IsRequired();
        builder.Property(e => e.DisplayName).HasMaxLength(200);
        builder.Property(e => e.Email).HasMaxLength(200);
        builder.Property(e => e.Phone).HasMaxLength(20);
        builder.Property(e => e.Company).HasMaxLength(200);
        builder.Property(e => e.Position).HasMaxLength(200);
        builder.Property(e => e.GuestGroup).HasMaxLength(100);
        builder.Property(e => e.TicketType).HasMaxLength(100);
        builder.Property(e => e.TableNumber).HasMaxLength(50);
        builder.Property(e => e.SeatNumber).HasMaxLength(500);
        builder.Property(e => e.Zone).HasMaxLength(100);
        builder.Property(e => e.InvitationCode).HasMaxLength(50).IsRequired();
        builder.Property(e => e.QrToken).HasMaxLength(500).IsRequired();
        builder.Property(e => e.CheckinGate).HasMaxLength(100);
        builder.Property(e => e.CheckinBy).HasMaxLength(200);
        builder.Property(e => e.Notes).HasMaxLength(1000);
        builder.Property(e => e.AvatarUrl).HasMaxLength(500);

        builder.HasIndex(e => new { e.EventId, e.GuestCode }).IsUnique();
        builder.HasIndex(e => new { e.EventId, e.InvitationCode }).IsUnique();
        builder.HasIndex(e => e.QrToken).IsUnique();
        builder.HasIndex(e => e.CheckinStatus);
        builder.HasIndex(e => e.EventId);
        builder.HasIndex(e => new { e.EventId, e.CheckinStatus });
        builder.HasIndex(e => e.CheckinTime);

        builder.HasOne(e => e.Event)
            .WithMany(ev => ev.Guests)
            .HasForeignKey(e => e.EventId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(e => e.SeatAssignments)
            .WithOne(sa => sa.Guest)
            .HasForeignKey(sa => sa.GuestId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
