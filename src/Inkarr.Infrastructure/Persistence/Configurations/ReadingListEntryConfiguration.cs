using Inkarr.Domain.ReadingLists;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inkarr.Infrastructure.Persistence.Configurations;

internal sealed class ReadingListEntryConfiguration : IEntityTypeConfiguration<ReadingListEntry>
{
    public void Configure(EntityTypeBuilder<ReadingListEntry> builder)
    {
        builder.ToTable("reading_list_entries");
        builder.HasKey(static e => e.Id);
        builder.Property(static e => e.Source).HasMaxLength(24).IsRequired();
        builder.Property(static e => e.ExternalId).HasMaxLength(200).IsRequired();
        builder.Property(static e => e.Title).HasMaxLength(300).IsRequired();
        builder.Property(static e => e.PrimaryAuthor).HasMaxLength(200);
        builder.Property(static e => e.Isbn13).HasMaxLength(20);
        builder.Property(static e => e.MatchedBookRef).HasMaxLength(80);
        builder.HasIndex(static e => new { e.UserId, e.Source, e.ExternalId }).IsUnique();
    }
}
