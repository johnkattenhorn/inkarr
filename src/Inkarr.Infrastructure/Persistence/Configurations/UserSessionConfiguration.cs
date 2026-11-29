using Inkarr.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inkarr.Infrastructure.Persistence.Configurations;

internal sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable("sessions");
        builder.HasKey(static s => s.Id);

        builder.Property(static s => s.TokenHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(static s => s.TokenHash).IsUnique();
        builder.HasIndex(static s => s.UserId);
    }
}
