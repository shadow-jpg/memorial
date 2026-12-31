using Memorial.Api.Modules.Gamification.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Memorial.Api.Modules.Gamification.Infrastructure;

public sealed class UserGamificationSettingsConfiguration : IEntityTypeConfiguration<UserGamificationSettings>
{
    public void Configure(EntityTypeBuilder<UserGamificationSettings> builder)
    {
        builder.ToTable("user_gamification_settings");
        builder.HasKey(item => item.UserId);
        builder.Property(item => item.AchievementsEnabled).HasDefaultValue(true);
        builder.Property(item => item.ShowPublic).HasDefaultValue(false);
    }
}
