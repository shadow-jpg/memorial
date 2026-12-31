using Memorial.Api.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Memorial.Api.Shared.Infrastructure;

public sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> builder)
    {
        builder.HasKey(auditEvent => auditEvent.Id);
        builder.Property(auditEvent => auditEvent.ActorRole).HasMaxLength(64).IsRequired();
        builder.Property(auditEvent => auditEvent.Action).HasMaxLength(100).IsRequired();
        builder.Property(auditEvent => auditEvent.TargetKind).HasMaxLength(32).IsRequired();
        builder.Property(auditEvent => auditEvent.ReasonCode).HasMaxLength(2000);
        builder.HasIndex(auditEvent => new { auditEvent.TargetKind, auditEvent.TargetId });
        builder.HasIndex(auditEvent => auditEvent.OccurredAt);
    }
}
