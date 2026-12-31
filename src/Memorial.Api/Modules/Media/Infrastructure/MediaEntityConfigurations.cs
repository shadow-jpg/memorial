using Memorial.Api.Modules.Media.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Memorial.Api.Modules.Media.Infrastructure;

public sealed class MediaAssetConfiguration : IEntityTypeConfiguration<MediaAsset>
{
    public void Configure(EntityTypeBuilder<MediaAsset> builder)
    {
        builder.HasKey(asset => asset.Id);
        builder.Property(asset => asset.SourceType).HasConversion<string>().HasMaxLength(32);
        builder.Property(asset => asset.Status).HasConversion<string>().HasMaxLength(32);
        builder.Property(asset => asset.StorageKey).HasMaxLength(512);
        builder.HasIndex(asset => asset.StorageKey).IsUnique();
        builder.Property(asset => asset.ExternalUrl).HasMaxLength(2048);
        builder.Property(asset => asset.ContentType).HasMaxLength(100);
        builder.Property(asset => asset.Sha256).HasMaxLength(64);
        builder.Property(asset => asset.Alt).HasMaxLength(1000).IsRequired();
        builder.Property(asset => asset.Caption).HasMaxLength(2000).IsRequired();
        builder.Property(asset => asset.Source).HasMaxLength(2048).IsRequired();
        builder.Property(asset => asset.Rights).HasMaxLength(2000).IsRequired();
        builder.HasIndex(asset => asset.OwnerUserId);
        builder.HasIndex(asset => new { asset.Status, asset.DeletedAt });
    }
}

public sealed class StorageCleanupTaskConfiguration : IEntityTypeConfiguration<StorageCleanupTask>
{
    public void Configure(EntityTypeBuilder<StorageCleanupTask> builder)
    {
        builder.HasKey(task => task.Id);
        builder.Property(task => task.StorageKey).HasMaxLength(512).IsRequired();
        builder.Property(task => task.Status).HasMaxLength(32).IsRequired();
        builder.Property(task => task.LastError).HasMaxLength(300);
        builder.HasIndex(task => new { task.Status, task.NextAttemptAt });
    }
}
