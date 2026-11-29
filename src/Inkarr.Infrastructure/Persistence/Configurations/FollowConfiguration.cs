using Inkarr.Domain.Follows;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inkarr.Infrastructure.Persistence.Configurations;

internal sealed class FollowConfiguration : IEntityTypeConfiguration<Follow>
{
    public void Configure(EntityTypeBuilder<Follow> builder)
    {
        builder.ToTable("follows");
        builder.HasKey(static f => f.Id);
        builder.Property(static f => f.Kind).HasMaxLength(16).IsRequired();
        builder.Property(static f => f.TargetKey).HasMaxLength(240).IsRequired();
        builder.Property(static f => f.TargetName).HasMaxLength(200).IsRequired();
        builder.Property(static f => f.SeenBookRefsCsv).HasMaxLength(16000);
        builder.HasIndex(static f => new { f.UserId, f.TargetKey }).IsUnique();
    }
}
