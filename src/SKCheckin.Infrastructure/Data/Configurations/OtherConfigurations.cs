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
        builder.HasOne(e => e.Event).WithMany(ev => ev.Checkins).HasForeignKey(e => e.EventId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(e => e.Guest).WithMany(g => g.Checkins).HasForeignKey(e => e.GuestId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(e => e.Gate).WithMany().HasForeignKey(e => e.GateId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class TemplateConfiguration : IEntityTypeConfiguration<Template>
{
    public void Configure(EntityTypeBuilder<Template> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Name).HasMaxLength(200).IsRequired();
        builder.Property(e => e.Description).HasMaxLength(1000);
        builder.Property(e => e.FileName).HasMaxLength(200).IsRequired();
        builder.Property(e => e.OriginalFileName).HasMaxLength(200).IsRequired();
        builder.Property(e => e.FilePath).HasMaxLength(500).IsRequired();
        builder.Property(e => e.PreviewImagePath).HasMaxLength(500);
        builder.HasIndex(e => e.EventId);
        builder.HasOne(e => e.Event).WithMany().HasForeignKey(e => e.EventId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class TemplateMappingConfiguration : IEntityTypeConfiguration<TemplateMapping>
{
    public void Configure(EntityTypeBuilder<TemplateMapping> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.FieldKey).HasMaxLength(100).IsRequired();
        builder.Property(e => e.LayerName).HasMaxLength(200);
        builder.Property(e => e.FontFamily).HasMaxLength(100);
        builder.Property(e => e.FontColor).HasMaxLength(20);
        builder.Property(e => e.DefaultValue).HasMaxLength(500);
        builder.Property(e => e.Notes).HasMaxLength(500);
        builder.HasIndex(e => new { e.TemplateId, e.FieldKey }).IsUnique();
        builder.HasOne(e => e.Template).WithMany(t => t.Mappings).HasForeignKey(e => e.TemplateId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ExportJobConfiguration : IEntityTypeConfiguration<ExportJob>
{
    public void Configure(EntityTypeBuilder<ExportJob> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.OutputPath).HasMaxLength(500);
        builder.Property(e => e.ZipFilePath).HasMaxLength(500);
        builder.Property(e => e.ErrorMessage).HasMaxLength(2000);
        builder.Property(e => e.FileNamePattern).HasMaxLength(200);
        builder.HasIndex(e => e.EventId);
        builder.HasIndex(e => e.Status);
        builder.HasOne(e => e.Event).WithMany().HasForeignKey(e => e.EventId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(e => e.Template).WithMany().HasForeignKey(e => e.TemplateId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ExportJobItemConfiguration : IEntityTypeConfiguration<ExportJobItem>
{
    public void Configure(EntityTypeBuilder<ExportJobItem> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.OutputFileName).HasMaxLength(300);
        builder.Property(e => e.OutputFilePath).HasMaxLength(500);
        builder.Property(e => e.ErrorMessage).HasMaxLength(2000);
        builder.HasOne(e => e.ExportJob).WithMany(j => j.Items).HasForeignKey(e => e.ExportJobId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(e => e.Guest).WithMany().HasForeignKey(e => e.GuestId).OnDelete(DeleteBehavior.Cascade);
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
        builder.Property(e => e.IpAddress).HasMaxLength(50);
        builder.Property(e => e.UserAgent).HasMaxLength(500);
        builder.HasIndex(e => new { e.EntityType, e.EntityId });
        builder.HasIndex(e => e.UserId);
        builder.HasIndex(e => e.Timestamp);
    }
}
