using Memorial.Api.Modules.Gamification.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Memorial.Api.Modules.Gamification.Infrastructure;

public sealed class AchievementDefinitionConfiguration : IEntityTypeConfiguration<AchievementDefinition>
{
    public void Configure(EntityTypeBuilder<AchievementDefinition> builder)
    {
        builder.ToTable("achievement_definition");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Code).HasMaxLength(64).IsRequired();
        builder.Property(item => item.Name).HasMaxLength(200).IsRequired();
        builder.Property(item => item.Description).HasMaxLength(1000).IsRequired();
        builder.Property(item => item.Category).HasMaxLength(32).IsRequired();
        builder.Property(item => item.UnitLabel).HasMaxLength(32).IsRequired();
        builder.Property(item => item.RuleType).HasMaxLength(64).IsRequired();
        builder.Property(item => item.Version).HasDefaultValue(1);
        builder.HasIndex(item => item.Code).IsUnique();
        builder.HasIndex(item => item.Category);
    }
}
