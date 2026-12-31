using Memorial.Api.Modules.Recommendations.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Memorial.Api.Modules.Recommendations.Infrastructure;

public sealed class EditorialPickConfiguration : IEntityTypeConfiguration<EditorialPick>
{
    public void Configure(EntityTypeBuilder<EditorialPick> builder)
    {
        builder.ToTable("editorial_pick");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.ShelfKey).HasMaxLength(64).IsRequired();
        builder.Property(item => item.Note).HasMaxLength(1000);
        builder.Property(item => item.IsActive).HasDefaultValue(true);
        builder.HasIndex(item => new { item.ShelfKey, item.WorkId }).IsUnique();
        builder.HasIndex(item => new { item.ShelfKey, item.IsActive });
        builder.HasOne(item => item.Work).WithMany().HasForeignKey(item => item.WorkId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
