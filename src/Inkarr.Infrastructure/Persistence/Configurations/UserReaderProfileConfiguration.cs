using Inkarr.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inkarr.Infrastructure.Persistence.Configurations;

internal sealed class UserReaderProfileConfiguration : IEntityTypeConfiguration<UserReaderProfile>
{
    public void Configure(EntityTypeBuilder<UserReaderProfile> builder)
    {
        builder.ToTable("user_reader_profiles");
        builder.HasKey(static p => p.UserId);

        builder.Property(static p => p.OpdsTokenHash).HasMaxLength(64);
        builder.Property(static p => p.KindleEmail).HasMaxLength(256);
    }
}
