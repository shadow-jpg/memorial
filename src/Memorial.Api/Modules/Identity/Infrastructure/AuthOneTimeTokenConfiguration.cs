using Memorial.Api.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Memorial.Api.Modules.Identity.Infrastructure;

public sealed class AuthOneTimeTokenConfiguration : IEntityTypeConfiguration<AuthOneTimeToken>
{
    public void Configure(EntityTypeBuilder<AuthOneTimeToken> builder)
    {
        builder.HasKey(token => token.Id);
        builder.Property(token => token.Purpose).HasMaxLength(32).IsRequired();
        builder.Property(token => token.TokenHash).HasMaxLength(64).IsRequired();
        builder.Property(token => token.Payload).HasMaxLength(64);
        builder.HasIndex(token => new { token.Purpose, token.TokenHash }).IsUnique();
        builder.HasIndex(token => new { token.UserId, token.ExpiresAt });
    }
}
