using Inkarr.Domain.Reader;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inkarr.Infrastructure.Persistence.Configurations;

internal sealed class ReadingProgressConfiguration : IEntityTypeConfiguration<ReadingProgress>
{
    public void Configure(EntityTypeBuilder<ReadingProgress> builder)
    {
        builder.ToTable("reading_progress");
        builder.HasKey(static x => new { x.UserId, x.BookKey });
        builder.Property(static x => x.BookKey).HasMaxLength(ReadingProgress.MaxBookKeyLength).IsRequired();
        builder.Property(static x => x.BookRef).HasMaxLength(ReadingProgress.MaxBookKeyLength).IsRequired();
        builder.Property(static x => x.Title).HasMaxLength(ReadingProgress.MaxTitleLength).IsRequired();
        builder.Property(static x => x.PrimaryAuthor).HasMaxLength(ReadingProgress.MaxAuthorLength).IsRequired();
        builder.Property(static x => x.CoverImage).HasMaxLength(ReadingProgress.MaxCoverImageLength);
        builder.Property(static x => x.Cfi).HasMaxLength(ReadingProgress.MaxCfiLength).IsRequired();
        builder.Property(static x => x.ChapterLabel).HasMaxLength(ReadingProgress.MaxChapterLabelLength);
        builder.HasIndex(static x => x.UserId);
    }
}
