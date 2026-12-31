using Memorial.Api.Modules.Gamification.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Memorial.Api.Modules.Gamification.Infrastructure;

public sealed class UserAchievementConfiguration : IEntityTypeConfiguration<UserAchievement>
{
    public void Configure(EntityTypeBuilder<UserAchievement> builder)
    {
        builder.ToTable("user_achievement");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.CalculationSource).HasMaxLength(64).IsRequired();
        builder.HasIndex(item => new { item.UserId, item.AchievementDefinitionId }).IsUnique();
        builder.HasOne(item => item.AchievementDefinition).WithMany()
            .HasForeignKey(item => item.AchievementDefinitionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
