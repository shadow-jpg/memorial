using Memorial.Api.Modules.Moderation.Domain.Copyright;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Memorial.Api.Modules.Moderation.Infrastructure;

public sealed class CopyrightCaseConfiguration : IEntityTypeConfiguration<CopyrightCase>
{
    public void Configure(EntityTypeBuilder<CopyrightCase> builder)
    {
        builder.ToTable("copyright_case");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.PublicCaseNumber).HasMaxLength(32).IsRequired();
        builder.Property(item => item.CaseStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(item => item.Resolution).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(item => item.TargetAction).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(item => item.JurisdictionProfile).HasMaxLength(16).IsRequired();
        builder.Property(item => item.ClaimantEmailHash).HasMaxLength(64).IsRequired();
        builder.Property(item => item.AccessTokenHash).HasMaxLength(64).IsRequired();
        builder.Property(item => item.EmailConfirmationTokenHash).HasMaxLength(64).IsRequired();
        builder.Property(item => item.ClaimantPublicName).HasMaxLength(150).IsRequired();
        builder.Property(item => item.AbuseFlagReason).HasMaxLength(2000);
        builder.Property(item => item.IdempotencyKey).HasMaxLength(200);
        builder.Property(item => item.Version).HasDefaultValue(1);
        builder.HasIndex(item => item.PublicCaseNumber).IsUnique();
        builder.HasIndex(item => item.IdempotencyKey).IsUnique();
        builder.HasIndex(item => item.ClaimantEmailHash);
        builder.HasIndex(item => new { item.CaseStatus, item.CreatedAt });
    }
}

public sealed class CasePartyConfiguration : IEntityTypeConfiguration<CaseParty>
{
    public void Configure(EntityTypeBuilder<CaseParty> builder)
    {
        builder.ToTable("case_party");
        builder.HasKey(item => item.Id);
        builder.HasOne<CopyrightCase>().WithMany().HasForeignKey(item => item.CaseId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(item => item.Role).HasMaxLength(16).IsRequired();
        builder.Property(item => item.PublicName).HasMaxLength(300).IsRequired();
        builder.Property(item => item.EncryptedEmail).IsRequired();
        builder.HasIndex(item => new { item.CaseId, item.Role });
        builder.HasIndex(item => item.UserId);
    }
}

public sealed class ClaimedWorkConfiguration : IEntityTypeConfiguration<ClaimedWork>
{
    public void Configure(EntityTypeBuilder<ClaimedWork> builder)
    {
        builder.ToTable("claimed_work");
        builder.HasKey(item => item.Id);
        builder.HasOne<CopyrightCase>().WithMany().HasForeignKey(item => item.CaseId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(item => item.Title).HasMaxLength(300).IsRequired();
        builder.Property(item => item.Author).HasMaxLength(300);
        builder.Property(item => item.FirstPublicationSource).HasMaxLength(500).IsRequired();
        builder.Property(item => item.RightsBasis).HasMaxLength(2000).IsRequired();
        builder.Property(item => item.RegistrationInfo).HasMaxLength(2000);
        builder.Property(item => item.LicenseInfo).HasMaxLength(4000);
        builder.HasIndex(item => item.CaseId).IsUnique();
    }
}

public sealed class CaseTargetConfiguration : IEntityTypeConfiguration<CaseTarget>
{
    public void Configure(EntityTypeBuilder<CaseTarget> builder)
    {
        builder.ToTable("case_target");
        builder.HasKey(item => item.Id);
        builder.HasOne<CopyrightCase>().WithMany().HasForeignKey(item => item.CaseId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(item => item.TargetType).HasMaxLength(16).IsRequired();
        builder.Property(item => item.WorkSlugAtFiling).HasMaxLength(300).IsRequired();
        builder.Property(item => item.BlockId).HasMaxLength(200);
        builder.Property(item => item.NormalizedUrl).HasMaxLength(2000).IsRequired();
        builder.Property(item => item.FragmentDescription).HasMaxLength(2000);
        builder.Property(item => item.ContentSnapshot).IsRequired();
        builder.Property(item => item.ContentSnapshotHash).HasMaxLength(64).IsRequired();
        builder.Property(item => item.VisibilityStateAtFiling).HasMaxLength(32).IsRequired();
        builder.Property(item => item.Action).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.HasIndex(item => new { item.TargetType, item.TargetId, item.Action });
        builder.HasIndex(item => item.WorkId);
        builder.HasIndex(item => item.WorkPartId);
        builder.HasIndex(item => new { item.CaseId, item.CreatedAt, item.Id });
    }
}

public sealed class EvidenceItemConfiguration : IEntityTypeConfiguration<EvidenceItem>
{
    public void Configure(EntityTypeBuilder<EvidenceItem> builder)
    {
        builder.ToTable("evidence_item");
        builder.HasKey(item => item.Id);
        builder.HasOne<CopyrightCase>().WithMany().HasForeignKey(item => item.CaseId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(item => item.FileName).HasMaxLength(500);
        builder.Property(item => item.ContentType).HasMaxLength(150).IsRequired();
        builder.Property(item => item.Sha256).HasMaxLength(64);
        builder.Property(item => item.ExternalUrl).HasMaxLength(2000);
        builder.Property(item => item.StorageKey).HasMaxLength(500);
        builder.Property(item => item.UploadedBySide).HasMaxLength(16).IsRequired();
        builder.Property(item => item.ScanStatus).HasMaxLength(32).IsRequired();
        builder.HasIndex(item => new { item.CaseId, item.CreatedAt });
    }
}

public sealed class CaseDeclarationConfiguration : IEntityTypeConfiguration<CaseDeclaration>
{
    public void Configure(EntityTypeBuilder<CaseDeclaration> builder)
    {
        builder.ToTable("case_declaration");
        builder.HasKey(item => item.Id);
        builder.HasOne<CopyrightCase>().WithMany().HasForeignKey(item => item.CaseId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(item => item.Version).HasMaxLength(32).IsRequired();
        builder.Property(item => item.Signature).HasMaxLength(300).IsRequired();
        builder.HasIndex(item => item.CaseId).IsUnique();
    }
}

public sealed class CounterNoticeConfiguration : IEntityTypeConfiguration<CounterNotice>
{
    public void Configure(EntityTypeBuilder<CounterNotice> builder)
    {
        builder.ToTable("counter_notice");
        builder.HasKey(item => item.Id);
        builder.HasOne<CopyrightCase>().WithMany().HasForeignKey(item => item.CaseId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(item => item.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(item => item.Signature).HasMaxLength(300);
        builder.HasIndex(item => new { item.Status, item.EarliestReinstatementDate });
        builder.HasIndex(item => item.CaseId);
    }
}

public sealed class LegalHoldConfiguration : IEntityTypeConfiguration<LegalHold>
{
    public void Configure(EntityTypeBuilder<LegalHold> builder)
    {
        builder.ToTable("legal_hold");
        builder.HasKey(item => item.Id);
        builder.HasOne<CopyrightCase>().WithMany().HasForeignKey(item => item.CaseId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(item => item.TargetType).HasMaxLength(16).IsRequired();
        builder.Property(item => item.Basis).HasMaxLength(4000).IsRequired();
        builder.Property(item => item.Territory).HasMaxLength(200).IsRequired();
        builder.Property(item => item.LiftReason).HasMaxLength(4000);
        builder.HasIndex(item => new { item.TargetType, item.TargetId, item.LiftedAt });
        builder.HasIndex(item => new { item.CaseId, item.LiftedAt });
        builder.HasIndex(item => item.WorkId);
    }
}

public sealed class CourtActionConfiguration : IEntityTypeConfiguration<CourtAction>
{
    public void Configure(EntityTypeBuilder<CourtAction> builder)
    {
        builder.ToTable("court_action");
        builder.HasKey(item => item.Id);
        builder.HasOne<CopyrightCase>().WithMany().HasForeignKey(item => item.CaseId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(item => item.Reference).HasMaxLength(2000).IsRequired();
        builder.Property(item => item.Notes).HasMaxLength(4000);
        builder.Property(item => item.ResolvedReason).HasMaxLength(4000);
        builder.HasIndex(item => new { item.CaseId, item.ResolvedAt });
    }
}

public sealed class CaseEventConfiguration : IEntityTypeConfiguration<CaseEvent>
{
    public void Configure(EntityTypeBuilder<CaseEvent> builder)
    {
        builder.ToTable("case_event");
        builder.HasKey(item => item.Id);
        builder.HasOne<CopyrightCase>().WithMany().HasForeignKey(item => item.CaseId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(item => item.EventType).HasMaxLength(64).IsRequired();
        builder.Property(item => item.PublicSummary).HasMaxLength(4000).IsRequired();
        builder.Property(item => item.InternalDetail).HasMaxLength(4000);
        builder.HasIndex(item => new { item.CaseId, item.CreatedAt, item.Id });
    }
}

public sealed class CaseMessageConfiguration : IEntityTypeConfiguration<CaseMessage>
{
    public void Configure(EntityTypeBuilder<CaseMessage> builder)
    {
        builder.ToTable("case_message");
        builder.HasKey(item => item.Id);
        builder.HasOne<CopyrightCase>().WithMany().HasForeignKey(item => item.CaseId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(item => item.Side).HasMaxLength(16).IsRequired();
        builder.Property(item => item.AuthorLabel).HasMaxLength(300).IsRequired();
        builder.HasIndex(item => new { item.CaseId, item.CreatedAt, item.Id });
    }
}

public sealed class CaseAppealConfiguration : IEntityTypeConfiguration<CaseAppeal>
{
    public void Configure(EntityTypeBuilder<CaseAppeal> builder)
    {
        builder.ToTable("case_appeal");
        builder.HasKey(item => item.Id);
        builder.HasOne<CopyrightCase>().WithMany().HasForeignKey(item => item.CaseId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(item => item.AppealSide).HasMaxLength(16).IsRequired();
        builder.Property(item => item.Status).HasMaxLength(16).IsRequired();
        builder.Property(item => item.ResolutionNote).HasMaxLength(4000);
        builder.HasIndex(item => new { item.Status, item.CreatedAt });
        builder.HasIndex(item => new { item.CaseId, item.AppealSide, item.Status });
    }
}

public sealed class ConfirmedInfringementRecordConfiguration : IEntityTypeConfiguration<ConfirmedInfringementRecord>
{
    public void Configure(EntityTypeBuilder<ConfirmedInfringementRecord> builder)
    {
        builder.ToTable("confirmed_infringement_record");
        builder.HasKey(item => item.Id);
        builder.HasOne<CopyrightCase>().WithMany().HasForeignKey(item => item.CaseId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(item => item.Reason).HasMaxLength(2000).IsRequired();
        builder.HasIndex(item => new { item.CaseId, item.UserId });
        builder.HasIndex(item => new { item.UserId, item.ReversedAt });
    }
}

public sealed class StaffCommandRecordConfiguration : IEntityTypeConfiguration<StaffCommandRecord>
{
    public void Configure(EntityTypeBuilder<StaffCommandRecord> builder)
    {
        builder.ToTable("staff_command_record");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.IdempotencyKey).HasMaxLength(200).IsRequired();
        builder.Property(item => item.CommandName).HasMaxLength(64).IsRequired();
        builder.Property(item => item.RequestHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(item => new { item.UserId, item.IdempotencyKey }).IsUnique();
        builder.HasIndex(item => item.CaseId);
    }
}
