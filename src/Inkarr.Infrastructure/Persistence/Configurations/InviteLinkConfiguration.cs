using Inkarr.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inkarr.Infrastructure.Persistence.Configurations;

internal sealed class InviteLinkConfiguration : IEntityTypeConfiguration<InviteLink>
{
    public void Configure(EntityTypeBuilder<InviteLink> builder)
    {
        builder.ToTable("invites");
        builder.HasKey(static i => i.Id);

        builder.Property(static i => i.TokenHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(static i => i.TokenHash).IsUnique();
        builder.Property(static i => i.Label).HasMaxLength(80);
    }
}
