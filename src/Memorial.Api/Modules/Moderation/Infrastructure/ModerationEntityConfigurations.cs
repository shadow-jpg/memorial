using Memorial.Api.Modules.Moderation.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Memorial.Api.Modules.Moderation.Infrastructure;

public sealed class MoratoriumConfiguration : IEntityTypeConfiguration<Moratorium>
{
    public void Configure(EntityTypeBuilder<Moratorium> builder)
    {
        builder.ToTable("moratorium");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.TargetType).HasMaxLength(16).IsRequired();
        builder.Property(item => item.ReasonCode).HasMaxLength(64).IsRequired();
        builder.Property(item => item.ReasonText).HasMaxLength(4000).IsRequired();
        builder.Property(item => item.InternalNote).HasMaxLength(4000);
        builder.Property(item => item.LiftReason).HasMaxLength(4000);
        builder.Property(item => item.IdempotencyKey).HasMaxLength(200);
        builder.HasIndex(item => new { item.CreatedBy, item.IdempotencyKey }).IsUnique();
        builder.HasIndex(item => new { item.TargetType, item.TargetId });
        builder.HasIndex(item => item.WorkId);
        builder.HasIndex(item => new { item.IsIndefinite, item.LiftedAt, item.EndsAt, item.ExpiredProcessedAt });
    }
}

public sealed class MoratoriumHistoryEntryConfiguration : IEntityTypeConfiguration<MoratoriumHistoryEntry>
{
    public void Configure(EntityTypeBuilder<MoratoriumHistoryEntry> builder)
    {
        builder.ToTable("moratorium_history");
        builder.HasKey(item => item.Id);
        builder.HasOne(item => item.Moratorium)
            .WithMany(item => item.History)
            .HasForeignKey(item => item.MoratoriumId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Property(item => item.EventType).HasMaxLength(32).IsRequired();
        builder.Property(item => item.ReasonCode).HasMaxLength(64);
        builder.Property(item => item.Note).HasMaxLength(4000);
        builder.HasIndex(item => new { item.MoratoriumId, item.OccurredAt, item.Id });
    }
}

public sealed class ModerationAppealConfiguration : IEntityTypeConfiguration<ModerationAppeal>
{
    public void Configure(EntityTypeBuilder<ModerationAppeal> builder)
    {
        builder.ToTable("moratorium_appeal");
        builder.HasKey(item => item.Id);
        builder.HasOne(item => item.Moratorium)
            .WithMany()
            .HasForeignKey(item => item.MoratoriumId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Property(item => item.Text).HasMaxLength(3000).IsRequired();
        builder.Property(item => item.Status).HasMaxLength(16).IsRequired();
        builder.Property(item => item.ReviewerNote).HasMaxLength(4000);
        builder.HasIndex(item => new { item.Status, item.CreatedAt });
        builder.HasIndex(item => new { item.MoratoriumId, item.AppellantUserId, item.Status });
    }
}

public sealed class NotificationOutboxMessageConfiguration : IEntityTypeConfiguration<NotificationOutboxMessage>
{
    public void Configure(EntityTypeBuilder<NotificationOutboxMessage> builder)
    {
        builder.ToTable("notification_outbox");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.RecipientEmail).HasMaxLength(320).IsRequired();
        builder.Property(item => item.Subject).HasMaxLength(500).IsRequired();
        builder.Property(item => item.PlainTextBody).IsRequired();
        builder.Property(item => item.TemplateKind).HasMaxLength(64).IsRequired();
        builder.Property(item => item.IdempotencyKey).HasMaxLength(500).IsRequired();
        builder.Property(item => item.LastError).HasMaxLength(200);
        builder.Property(item => item.AttemptCount).HasDefaultValue(0);
        builder.HasIndex(item => item.IdempotencyKey).IsUnique();
        builder.HasIndex(item => new { item.SentAt, item.SendAfter, item.CreatedAt });
    }
}

public sealed class UserReputationLedgerEntryConfiguration : IEntityTypeConfiguration<UserReputationLedgerEntry>
{
    public void Configure(EntityTypeBuilder<UserReputationLedgerEntry> builder)
    {
        builder.ToTable("user_reputation_ledger");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.SourceKind).HasMaxLength(32).IsRequired();
        builder.Property(item => item.Reason).HasMaxLength(2000).IsRequired();
        builder.Property(item => item.Reversed).HasDefaultValue(false);
        builder.HasIndex(item => new { item.SourceKind, item.SourceRecordId }).IsUnique();
        builder.HasIndex(item => new { item.UserId, item.Reversed });
    }
}
