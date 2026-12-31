using System.Text.Json;
using System.Text.Json.Serialization;
using Memorial.Api.Modules.Catalog.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Memorial.Api.Modules.Catalog.Infrastructure;

public sealed class AuthorConfiguration : IEntityTypeConfiguration<Author>
{
    public void Configure(EntityTypeBuilder<Author> builder)
    {
        builder.HasKey(author => author.Id);
        builder.Property(author => author.Slug).HasMaxLength(200).IsRequired();
        builder.HasIndex(author => author.Slug).IsUnique();
        builder.Property(author => author.DisplayName).HasMaxLength(300).IsRequired();
        builder.HasIndex(author => author.DisplayName).HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.Property(author => author.Biography).IsRequired();
    }
}

public sealed class WorkConfiguration : IEntityTypeConfiguration<Work>
{
    public void Configure(EntityTypeBuilder<Work> builder)
    {
        builder.HasKey(work => work.Id);
        builder.HasOne(work => work.Author)
            .WithMany(author => author.Works)
            .HasForeignKey(work => work.AuthorId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(work => work.Title).HasMaxLength(400).IsRequired();
        builder.Property(work => work.Slug).HasMaxLength(240).IsRequired();
        builder.HasIndex(work => work.Slug).IsUnique();
        builder.Property(work => work.Type).HasConversion<string>().HasMaxLength(32);
        builder.Property(work => work.Annotation).IsRequired();
        builder.Property(work => work.Isbn).HasMaxLength(32);
        builder.Property(work => work.AccessModel).HasConversion<string>().HasMaxLength(32);
        builder.Property(work => work.RightsStatus).HasConversion<string>().HasMaxLength(32);
        builder.Property(work => work.Status).HasConversion<string>().HasMaxLength(32);
        builder.Property(work => work.ModerationStatus).HasConversion<string>().HasMaxLength(32);
        builder.Property(work => work.ModerationRejectionReason).HasMaxLength(2000);
        builder.Property(work => work.SubmissionStatus).HasMaxLength(32).HasDefaultValue("none");
        builder.Property(work => work.IsSubmittedForReview).HasDefaultValue(false);
        builder.Property(work => work.IsSearchIndexVisible).HasDefaultValue(true);
        builder.Property(work => work.PendingVisibilityReindex).HasDefaultValue(false);
        builder.HasIndex(work => work.PendingVisibilityReindex);
        builder.Property(work => work.RestrictCopying).HasDefaultValue(false);
        builder.Property(work => work.HasSoldCopies).HasDefaultValue(false);
        builder.HasIndex(work => work.OwnerUserId);
        builder.HasIndex(work => new { work.IsSubmittedForReview, work.SubmissionStatus });
        builder.Property(work => work.DeleteReason).HasMaxLength(2000);
        builder.Property(work => work.CoverUrl).HasMaxLength(2048);
        builder.Property(work => work.SourceUrl).HasMaxLength(2048);
        builder.HasIndex(work => work.Tags).HasMethod("gin");
        builder.HasIndex(work => work.Title).HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasIndex(work => work.Annotation).HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasIndex(work => new { work.Status, work.ModerationStatus, work.PublishedAt });
    }
}

public sealed class WorkPartConfiguration : IEntityTypeConfiguration<WorkPart>
{
    public void Configure(EntityTypeBuilder<WorkPart> builder)
    {
        builder.HasKey(part => part.Id);
        builder.HasOne(part => part.Work)
            .WithMany(work => work.Parts)
            .HasForeignKey(part => part.WorkId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Property(part => part.Title).HasMaxLength(400).IsRequired();
        builder.Property(part => part.Slug).HasMaxLength(240).IsRequired();
        builder.HasIndex(part => new { part.WorkId, part.Slug }).IsUnique();
        builder.HasIndex(part => new { part.WorkId, part.Order });
    }
}

public sealed class WorkVersionConfiguration : IEntityTypeConfiguration<WorkVersion>
{
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    public void Configure(EntityTypeBuilder<WorkVersion> builder)
    {
        builder.HasKey(version => version.Id);
        builder.HasOne(version => version.WorkPart)
            .WithMany(part => part.Versions)
            .HasForeignKey(version => version.WorkPartId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(version => version.WorkId);
        builder.HasIndex(version => new { version.WorkPartId, version.VersionNumber }).IsUnique();
        builder.Property(version => version.ChangeSummary).IsRequired();
        builder.Property(version => version.IsDraft).HasDefaultValue(false);

        var converter = new ValueConverter<List<ContentBlock>, string>(
            blocks => JsonSerializer.Serialize(blocks, JsonOptions),
            json => JsonSerializer.Deserialize<List<ContentBlock>>(json, JsonOptions) ?? new List<ContentBlock>());
        var comparer = new ValueComparer<List<ContentBlock>>(
            (left, right) => Serialize(left) == Serialize(right),
            blocks => StringComparer.Ordinal.GetHashCode(Serialize(blocks)),
            blocks => JsonSerializer.Deserialize<List<ContentBlock>>(Serialize(blocks), JsonOptions) ?? new List<ContentBlock>());
        builder.Property(version => version.Blocks)
            .HasConversion(converter)
            .HasColumnType("jsonb")
            .Metadata.SetValueComparer(comparer);
    }

    private static string Serialize(List<ContentBlock>? blocks)
    {
        return JsonSerializer.Serialize(blocks ?? [], JsonOptions);
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return options;
    }
}

public sealed class WorkSlugHistoryConfiguration : IEntityTypeConfiguration<WorkSlugHistory>
{
    public void Configure(EntityTypeBuilder<WorkSlugHistory> builder)
    {
        builder.HasKey(history => history.Id);
        builder.HasOne(history => history.Work)
            .WithMany()
            .HasForeignKey(history => history.WorkId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Property(history => history.OldSlug).HasMaxLength(240).IsRequired();
        builder.HasIndex(history => history.OldSlug).IsUnique();
    }
}

public sealed class RemovedContentTombstoneConfiguration : IEntityTypeConfiguration<RemovedContentTombstone>
{
    public void Configure(EntityTypeBuilder<RemovedContentTombstone> builder)
    {
        builder.HasKey(tombstone => tombstone.Id);
        builder.Property(tombstone => tombstone.OriginalSlug).HasMaxLength(240).IsRequired();
        builder.HasIndex(tombstone => tombstone.OriginalSlug).IsUnique();
        builder.Property(tombstone => tombstone.Kind).HasMaxLength(16).IsRequired();
        builder.Property(tombstone => tombstone.ActorRole).HasMaxLength(64).IsRequired();
    }
}
