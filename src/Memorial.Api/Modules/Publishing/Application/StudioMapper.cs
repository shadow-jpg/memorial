using Memorial.Api.Modules.Catalog.Domain;

namespace Memorial.Api.Modules.Publishing.Application;

public static class StudioMapper
{
    public static StudioWorkDto Work(Work work, int partCount)
    {
        return new StudioWorkDto(
            work.Id, work.AuthorId, work.OwnerUserId, work.Title, work.Slug, work.Type,
            work.Annotation, work.Isbn, work.PublicationYear, work.IsCompleted, work.AccessModel,
            work.RestrictCopying, work.IsMemorial, work.Status, work.ModerationStatus,
            work.SubmissionStatus, work.IsSubmittedForReview, work.ModerationRejectionReason,
            work.DeletedAt, work.HasPublicText, work.RightsStatus, work.PublishedAt,
            work.UpdatedAt, work.CreatedAt, work.Tags.ToArray(), work.CoverUrl, work.CoverAlt,
            work.SourceUrl, partCount);
    }

    public static StudioPartDto Part(WorkPart part)
    {
        return new StudioPartDto(
            part.Id, part.WorkId, part.Title, part.Slug, part.Order, part.IsPreview,
            part.CurrentPublishedVersionId, part.Versions.Count, part.DeletedAt);
    }

    public static StudioVersionDto Version(WorkVersion version, Guid? currentPublishedVersionId)
    {
        return new StudioVersionDto(
            version.Id, version.VersionNumber, version.CreatedAt, version.ChangeSummary,
            version.Id == currentPublishedVersionId, version.IsDraft, version.WorkPartId,
            version.WorkId, CloneBlocks(version.Blocks));
    }

    public static StudioVersionSummaryDto Summary(WorkVersion version, Guid? currentPublishedVersionId)
    {
        return new StudioVersionSummaryDto(
            version.Id, version.VersionNumber, version.CreatedAt, version.ChangeSummary,
            version.Id == currentPublishedVersionId, version.IsDraft);
    }

    public static List<ContentBlock> CloneBlocks(IEnumerable<ContentBlock> blocks)
    {
        return blocks.Select(block => new ContentBlock
        {
            BlockId = block.BlockId,
            Type = block.Type,
            Text = block.Text,
            Level = block.Level,
            MediaAssetId = block.MediaAssetId,
            ImageUrl = block.ImageUrl,
            Alt = block.Alt,
            Caption = block.Caption,
            Source = block.Source,
            Rights = block.Rights,
            Width = block.Width,
            Height = block.Height,
            IsExternal = block.IsExternal
        }).ToList();
    }
}
