using Inkarr.Domain.Requests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inkarr.Infrastructure.Persistence.Configurations;

internal sealed class BookRequestConfiguration : IEntityTypeConfiguration<BookRequest>
{
    public void Configure(EntityTypeBuilder<BookRequest> builder)
    {
        builder.ToTable("requests");
        builder.HasKey(static r => r.Id);

        builder.Property(static r => r.BookRef).HasMaxLength(80).IsRequired();
        builder.HasIndex(static r => r.BookRef);

        builder.Property(static r => r.Title).HasMaxLength(300).IsRequired();
        builder.Property(static r => r.PrimaryAuthor).HasMaxLength(200).IsRequired();
        builder.Property(static r => r.Isbn13).HasMaxLength(20);
        builder.Property(static r => r.CoverImage).HasMaxLength(1024);
        builder.Property(static r => r.PreferredFormat).HasConversion<string>().HasMaxLength(16);
        builder.Property(static r => r.Status).HasConversion<string>().HasMaxLength(24);
        builder.Property(static r => r.AcquisitionClient).HasMaxLength(32);
        builder.Property(static r => r.AcquisitionRef).HasMaxLength(128);
        builder.Property(static r => r.Eta).HasMaxLength(64);
        builder.Property(static r => r.MessageCode).HasMaxLength(128);
        builder.Property(static r => r.LibraryItemId).HasMaxLength(128);
        builder.Property(static r => r.LibraryLink).HasMaxLength(1024);
        builder.Property(static r => r.ImportedFilePath).HasMaxLength(1024);
    }
}
