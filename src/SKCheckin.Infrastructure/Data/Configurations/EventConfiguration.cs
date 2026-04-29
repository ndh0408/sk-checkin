using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SKCheckin.Domain.Entities;

namespace SKCheckin.Infrastructure.Data.Configurations;

public class EventConfiguration : IEntityTypeConfiguration<Event>
{
    public void Configure(EntityTypeBuilder<Event> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.EventCode).HasMaxLength(50).IsRequired();
        builder.Property(e => e.EventName).HasMaxLength(200).IsRequired();
        builder.Property(e => e.Description).HasMaxLength(2000);
        builder.Property(e => e.Venue).HasMaxLength(500);
        builder.Property(e => e.QrSecret).HasMaxLength(200).IsRequired();
        builder.Property(e => e.CreatedBy).HasMaxLength(200);
        builder.Property(e => e.BackgroundImageUrl).HasMaxLength(500);

        builder.HasIndex(e => e.EventCode).IsUnique();
        builder.HasIndex(e => e.Status);
        builder.HasIndex(e => e.EventDate);
        builder.HasIndex(e => new { e.Status, e.EventDate });
        // Supports EventService.GetAllAsync role-based filter "WHERE CreatedBy = ? ORDER BY EventDate DESC"
        builder.HasIndex(e => new { e.CreatedBy, e.EventDate });
    }
}
