using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Media.Domain;
using Memorial.Api.Modules.Publishing.Application;
using Memorial.Api.Modules.Publishing.Domain;
using Memorial.Api.Modules.Reading.Application;
using Memorial.Api.Modules.Reading.Domain;
using Memorial.Api.Shared.Api;
using Memorial.Api.Shared.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Moderation.Api;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.ModerationPolicy)]
[Route("api/v1/moderation/submissions")]
public sealed class SubmissionModerationController(
    MemorialDbContext db,
    IStudioAuthorization authorization,
    INotificationWriter notificationWriter) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<SubmissionQueueItemDto[]>> Queue(CancellationToken cancellationToken)
    {
        var works = await db.Set<Work>().AsNoTracking().Include(work => work.Author)
            .Where(work => work.IsSubmittedForReview && work.SubmissionStatus == "pendingReview")
            .OrderBy(work => work.UpdatedAt).ThenBy(work => work.Id)
            .ToListAsync(cancellationToken);
        var ids = works.Select(work => work.Id).ToArray();
        var counts = await db.Set<WorkPart>().AsNoTracking()
            .Where(part => ids.Contains(part.WorkId) && part.DeletedAt == null)
            .GroupBy(part => part.WorkId)
            .Select(group => new { WorkId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.WorkId, item => item.Count, cancellationToken);
        return Ok(works.Select(work => new SubmissionQueueItemDto(
            StudioMapper.Work(work, counts.GetValueOrDefault(work.Id)),
            work.Author.DisplayName)).ToArray());
    }

    [HttpGet("{workId:guid}")]
    public async Task<IActionResult> Detail(Guid workId, CancellationToken cancellationToken)
    {
        var work = await db.Set<Work>().AsNoTracking()
            .Include(item => item.Parts).ThenInclude(part => part.Versions)
            .SingleOrDefaultAsync(item => item.Id == workId && item.IsSubmittedForReview, cancellationToken);
        if (work is null) return NotFound();
        var parts = work.Parts.Where(part => part.DeletedAt == null)
            .OrderBy(part => part.Order).ThenBy(part => part.Id)
            .Select(part =>
            {
                var version = part.Versions.OrderByDescending(item => item.VersionNumber).FirstOrDefault();
                return new SubmissionPartDto(
                    StudioMapper.Part(part),
                    version is null ? null : StudioMapper.Version(version, part.CurrentPublishedVersionId));
            }).ToArray();
        return Ok(new SubmissionDetailDto(
            StudioMapper.Work(work, parts.Length),
            parts));
    }

    [HttpPost("{workId:guid}/approve")]
    public async Task<IActionResult> Approve(
        Guid workId,
        ModerationDecisionRequest request,
        CancellationToken cancellationToken)
    {
        var actor = authorization.GetActor(User);
        var work = await db.Set<Work>().Include(item => item.Author)
            .Include(item => item.Parts).ThenInclude(part => part.Versions)
            .SingleOrDefaultAsync(item => item.Id == workId, cancellationToken);
        if (work is null) return NotFound();
        if (!work.IsSubmittedForReview || work.SubmissionStatus != "pendingReview")
            return ApiProblem.Create(409, "not_pending_review", "Произведение не ожидает проверки.");

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var publishedVersionIds = new List<Guid>();
        var newlyPublishedParts = new List<WorkPart>();
        var isFirstPublication = work.PublishedAt is null;
        var hasText = false;
        foreach (var part in work.Parts.Where(part => part.DeletedAt == null))
        {
            var version = part.Versions.OrderByDescending(item => item.VersionNumber).FirstOrDefault();
            if (version is null) continue;
            if (part.CurrentPublishedVersionId is null) newlyPublishedParts.Add(part);
            version.IsDraft = false;
            part.CurrentPublishedVersionId = version.Id;
            part.UpdatedAt = now;
            publishedVersionIds.Add(version.Id);
            hasText |= version.Blocks.Any(block => block.Type != ContentBlockType.Image &&
                                                   block.Type != ContentBlockType.PageBreak &&
                                                   !string.IsNullOrWhiteSpace(block.Text));
        }

        work.Status = WorkStatus.Published;
        work.ModerationStatus = ModerationStatus.Approved;
        work.ModerationRejectionReason = null;
        work.SubmissionStatus = "approved";
        work.IsSubmittedForReview = false;
        work.PublishedAt ??= now;
        work.RightsStatus = RightsStatus.Confirmed;
        work.AnonymousAccessAllowed = work.AccessModel == AccessModel.Free;
        work.HasPublicText = work.AnonymousAccessAllowed && work.RightsStatus == RightsStatus.Confirmed && hasText;
        work.UpdatedAt = now;
        if (publishedVersionIds.Count > 0)
        {
            var mediaIds = await db.Set<WorkVersionMedia>()
                .Where(reference => publishedVersionIds.Contains(reference.WorkVersionId))
                .Select(reference => reference.MediaAssetId).Distinct().ToListAsync(cancellationToken);
            var assets = await db.Set<MediaAsset>().Where(asset =>
                mediaIds.Contains(asset.Id) && asset.SourceType == MediaSourceType.ManagedS3 &&
                asset.OwnerUserId == work.OwnerUserId).ToListAsync(cancellationToken);
            foreach (var asset in assets) asset.IsPrivate = false;
        }

        if (work.OwnerUserId is { } ownerId)
        {
            await notificationWriter.NotifyUserAsync(db, ownerId, "moderation",
                "Модерация: работа одобрена", work.Title, $"/studio/edit/{work.Id}", work.Id,
                $"mod:approve:{work.Id}:{publishedVersionIds.OrderBy(id => id).LastOrDefault()}", now, cancellationToken);
        }

        if (isFirstPublication || newlyPublishedParts.Count > 0)
        {
            var subscriberIds = await db.Set<AuthorSubscription>()
                .Where(subscription => subscription.AuthorId == work.AuthorId)
                .Select(subscription => subscription.UserId).ToListAsync(cancellationToken);
            foreach (var subscriberId in subscriberIds)
            {
                if (isFirstPublication)
                {
                    await notificationWriter.NotifyUserAsync(db, subscriberId, "newWork", work.Title,
                        $"Новая работа автора {work.Author.DisplayName}.", $"/works/{work.Slug}", work.Id,
                        $"sub:newWork:{work.Id}", now, cancellationToken);
                }
                else
                {
                    foreach (var part in newlyPublishedParts)
                    {
                        await notificationWriter.NotifyUserAsync(db, subscriberId, "newPart",
                            $"{work.Title}: {part.Title}", $"Новая часть у автора {work.Author.DisplayName}.",
                            $"/works/{work.Slug}", work.Id, $"sub:newPart:{part.Id}", now, cancellationToken);
                    }
                }
            }
        }

        AuditEventWriter.Add(db, actor.UserId, actor.RoleLabel, "submission_approved", "work", work.Id, request.Note, now);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Ok(StudioMapper.Work(work, work.Parts.Count(part => part.DeletedAt == null)));
    }

    [HttpPost("{workId:guid}/reject")]
    public async Task<IActionResult> Reject(
        Guid workId,
        ModerationDecisionRequest request,
        CancellationToken cancellationToken)
    {
        var actor = authorization.GetActor(User);
        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length is < 5 or > 2000)
            return ApiProblem.Create(400, "invalid_rejection_reason", "Причина должна содержать от 5 до 2000 символов.");
        var work = await db.Set<Work>().Include(item => item.Parts)
            .SingleOrDefaultAsync(item => item.Id == workId, cancellationToken);
        if (work is null) return NotFound();
        if (!work.IsSubmittedForReview || work.SubmissionStatus != "pendingReview")
            return ApiProblem.Create(409, "not_pending_review", "Произведение не ожидает проверки.");
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        work.SubmissionStatus = "rejected";
        work.IsSubmittedForReview = false;
        work.ModerationRejectionReason = reason;
        if (work.PublishedAt is null)
        {
            work.Status = WorkStatus.Draft;
            work.ModerationStatus = ModerationStatus.Rejected;
        }

        work.UpdatedAt = now;
        if (work.OwnerUserId is { } ownerId)
        {
            await notificationWriter.NotifyUserAsync(db, ownerId, "moderation",
                "Модерация: работа отклонена", reason, $"/studio/edit/{work.Id}", work.Id,
                $"mod:reject:{work.Id}:{now.UtcTicks}", now, cancellationToken);
        }

        AuditEventWriter.Add(db, actor.UserId, actor.RoleLabel, "submission_rejected", "work", work.Id, reason);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Ok(StudioMapper.Work(work, work.Parts.Count(part => part.DeletedAt == null)));
    }
}
