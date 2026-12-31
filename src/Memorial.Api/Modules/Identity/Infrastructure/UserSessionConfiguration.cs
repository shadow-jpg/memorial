using Memorial.Api.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Memorial.Api.Modules.Identity.Infrastructure;

public sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.HasKey(session => session.Id);
        builder.Property(session => session.UserAgent).HasMaxLength(200);
        builder.HasIndex(session => session.UserId);
        builder.HasIndex(session => new { session.UserId, session.ExpiresAt });
    }
}
