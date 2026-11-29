using Inkarr.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inkarr.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users");
        builder.HasKey(static u => u.Id);

        builder.Property(static u => u.Username).HasMaxLength(64).IsRequired();
        builder.Property(static u => u.NormalizedUsername).HasMaxLength(64).IsRequired();
        builder.HasIndex(static u => u.NormalizedUsername).IsUnique();

        builder.Property(static u => u.Email).HasMaxLength(256);
        builder.Property(static u => u.NormalizedEmail).HasMaxLength(256);
        builder.HasIndex(static u => u.NormalizedEmail);
        builder.Property(static u => u.Role).HasConversion<string>().HasMaxLength(16);
        builder.Property(static u => u.PreferredFormat).HasConversion<string>().HasMaxLength(16);
        builder.Property(static u => u.PasswordHash).HasMaxLength(512);
        builder.Property(static u => u.OidcSubject).HasMaxLength(256);
    }
}
