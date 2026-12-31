using Memorial.Api.Modules.Gamification.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Memorial.Api.Modules.Gamification.Infrastructure;

public sealed class PurchaseRecordConfiguration : IEntityTypeConfiguration<PurchaseRecord>
{
    public void Configure(EntityTypeBuilder<PurchaseRecord> builder)
    {
        builder.ToTable("purchase_record");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Source).HasMaxLength(200).IsRequired();
        builder.Property(item => item.IdempotencyKey).HasMaxLength(200);
        builder.HasIndex(item => new { item.UserId, item.RefundedAt });
        builder.HasIndex(item => new { item.UserId, item.IdempotencyKey }).IsUnique();
    }
}
