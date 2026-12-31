using Memorial.Api.Modules.Gamification.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Memorial.Api.Modules.Gamification.Infrastructure;

public sealed class UserMemorialExplorationConfiguration : IEntityTypeConfiguration<UserMemorialExploration>
{
    public void Configure(EntityTypeBuilder<UserMemorialExploration> builder)
    {
        builder.ToTable("user_memorial_exploration");
        builder.HasKey(item => new { item.UserId, item.Kind, item.TargetKey });
        builder.Property(item => item.Kind).HasMaxLength(32).IsRequired();
        builder.Property(item => item.TargetKey).HasMaxLength(200).IsRequired();
    }
}
