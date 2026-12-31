using Memorial.Api.Modules.Archive.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Memorial.Api.Modules.Archive.Infrastructure;

public sealed class ChronologyEventConfiguration : IEntityTypeConfiguration<ChronologyEvent>
{
    public void Configure(EntityTypeBuilder<ChronologyEvent> builder)
    {
        builder.HasKey(item => item.Id);
        builder.Property(item => item.DateLabel).HasMaxLength(120).IsRequired();
        builder.Property(item => item.Title).HasMaxLength(400).IsRequired();
        builder.Property(item => item.Description).IsRequired();
        builder.Property(item => item.SourceUrl).HasMaxLength(2048).IsRequired();
        builder.Property(item => item.SourceTitle).HasMaxLength(400).IsRequired();
        builder.Property(item => item.VerificationStatus).HasConversion<string>().HasMaxLength(32);
        builder.HasIndex(item => new { item.SortYear, item.SortOrder });
    }
}

public sealed class MemoryBookEntryConfiguration : IEntityTypeConfiguration<MemoryBookEntry>
{
    public void Configure(EntityTypeBuilder<MemoryBookEntry> builder)
    {
        builder.ToTable("memory_book_entry");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.AuthorDisplayName).HasMaxLength(80).IsRequired();
        builder.Property(item => item.Text).HasMaxLength(2000).IsRequired();
        builder.Property(item => item.Status).HasMaxLength(16).IsRequired();
        builder.Property(item => item.ModerationReason).HasMaxLength(2000);
        builder.Property(item => item.IdempotencyKey).HasMaxLength(200);
        builder.Property(item => item.SpamSuspected).HasDefaultValue(false);
        builder.HasIndex(item => item.AuthorUserId);
        builder.HasIndex(item => new { item.AuthorUserId, item.IdempotencyKey }).IsUnique();
        builder.HasIndex(item => new { item.Status, item.CreatedAt });
    }
}

public sealed class ArchiveMediaItemConfiguration : IEntityTypeConfiguration<ArchiveMediaItem>
{
    public void Configure(EntityTypeBuilder<ArchiveMediaItem> builder)
    {
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Kind).HasConversion<string>().HasMaxLength(32);
        builder.Property(item => item.Title).HasMaxLength(400).IsRequired();
        builder.Property(item => item.Url).HasMaxLength(2048).IsRequired();
        builder.Property(item => item.Alt).IsRequired();
        builder.Property(item => item.Caption).IsRequired();
        builder.Property(item => item.SourceUrl).HasMaxLength(2048);
        builder.Property(item => item.Rights).IsRequired();
        builder.HasIndex(item => new { item.IsPublished, item.SortOrder });
    }
}
