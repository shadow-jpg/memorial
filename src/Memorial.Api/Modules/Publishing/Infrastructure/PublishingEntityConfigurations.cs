using Memorial.Api.Modules.Publishing.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Memorial.Api.Modules.Publishing.Infrastructure;

public sealed class WorkVersionMediaConfiguration : IEntityTypeConfiguration<WorkVersionMedia>
{
    public void Configure(EntityTypeBuilder<WorkVersionMedia> builder)
    {
        builder.HasKey(reference => new { reference.WorkVersionId, reference.MediaAssetId });
        builder.HasOne(reference => reference.WorkVersion)
            .WithMany()
            .HasForeignKey(reference => reference.WorkVersionId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(reference => reference.MediaAsset)
            .WithMany()
            .HasForeignKey(reference => reference.MediaAssetId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(reference => reference.MediaAssetId);
        builder.HasIndex(reference => reference.WorkId);
    }
}

public sealed class DeletionConfirmationConfiguration : IEntityTypeConfiguration<DeletionConfirmation>
{
    public void Configure(EntityTypeBuilder<DeletionConfirmation> builder)
    {
        builder.HasKey(confirmation => confirmation.Id);
        builder.Property(confirmation => confirmation.TokenHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(confirmation => confirmation.TokenHash).IsUnique();
        builder.Property(confirmation => confirmation.TargetKind).HasMaxLength(16).IsRequired();
        builder.Property(confirmation => confirmation.Mode).HasMaxLength(16).IsRequired();
        builder.HasIndex(confirmation => new { confirmation.UserId, confirmation.TargetKind, confirmation.TargetId });
    }
}
