using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SKCheckin.Domain.Entities;

namespace SKCheckin.Infrastructure.Data.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Username).HasMaxLength(100).IsRequired();
        builder.Property(e => e.Email).HasMaxLength(200).IsRequired();
        builder.Property(e => e.PasswordHash).HasMaxLength(500).IsRequired();
        builder.Property(e => e.FullName).HasMaxLength(200).IsRequired();
        builder.Property(e => e.LastLoginIp).HasMaxLength(50);
        builder.Property(e => e.RefreshToken).HasMaxLength(500);
        builder.Property(e => e.InvitationToken).HasMaxLength(200);
        builder.Property(e => e.SecurityStamp).HasMaxLength(64).IsRequired();
        builder.Property(e => e.ResetPasswordToken).HasMaxLength(200);

        builder.HasIndex(e => e.Username).IsUnique();
        builder.HasIndex(e => e.Email).IsUnique();
        builder.HasIndex(e => e.IsActive);
    }
}
