using Memorial.Api.Modules.Recommendations.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Memorial.Api.Modules.Recommendations.Infrastructure;

public sealed class UserWorkFeedbackConfiguration : IEntityTypeConfiguration<UserWorkFeedback>
{
    public void Configure(EntityTypeBuilder<UserWorkFeedback> builder)
    {
        builder.ToTable("user_work_feedback");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Feedback).HasMaxLength(32).IsRequired();
        builder.HasIndex(item => new { item.UserId, item.WorkId }).IsUnique();
        builder.HasOne(item => item.Work).WithMany().HasForeignKey(item => item.WorkId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
