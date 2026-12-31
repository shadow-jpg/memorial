using System.Security.Cryptography;
using System.Text;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Identity.Domain;
using Memorial.Api.Modules.Media.Domain;
using Memorial.Api.Modules.Publishing.Application;
using Memorial.Api.Modules.Publishing.Domain;
using Memorial.Api.Modules.Reading.Domain;
using Memorial.Api.Shared.Api;
using Memorial.Api.Shared.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Publishing.Api;

[ApiController]
[Authorize]
[Route("api/v1/studio")]
public sealed class DeletionController(
    MemorialDbContext db,
    IStudioAuthorization authorization,
    IDeletionGuard deletionGuard,
    UserManager<ApplicationUser> userManager,
    OneTimeTokenService oneTimeTokens) : ControllerBase
{
    [HttpPost("works/{workId:guid}/soft-delete")]
    public Task<IActionResult> SoftDeleteWork(Guid workId, DeleteReasonRequest request, CancellationToken cancellationToken)
    {
        return SoftDeleteAsync(workId, "work", request.Reason, cancellationToken);
    }

    [HttpPost("parts/{partId:guid}/soft-delete")]
    public Task<IActionResult> SoftDeletePart(Guid partId, DeleteReasonRequest request, CancellationToken cancellationToken)
    {
        return SoftDeleteAsync(partId, "part", request.Reason, cancellationToken);
    }

    [HttpPost("works/{workId:guid}/restore")]
    public Task<IActionResult> RestoreWork(Guid workId, CancellationToken cancellationToken)
    {
        return RestoreAsync(workId, "work", cancellationToken);
    }

    [HttpPost("parts/{partId:guid}/restore")]
    public Task<IActionResult> RestorePart(Guid partId, CancellationToken cancellationToken)
    {
        return RestoreAsync(partId, "part", cancellationToken);
    }

    [HttpPost("works/{workId:guid}/deletion-preview")]
    public Task<IActionResult> PreviewWork(Guid workId, DeletionPreviewRequest request, CancellationToken cancellationToken)
    {
        return PreviewAsync(workId, "work", request, cancellationToken);
    }

    [HttpPost("parts/{partId:guid}/deletion-preview")]
    public Task<IActionResult> PreviewPart(Guid partId, DeletionPreviewRequest request, CancellationToken cancellationToken)
    {
        return PreviewAsync(partId, "part", request, cancellationToken);
    }

    [HttpPost("works/{workId:guid}/hard-delete")]
    public Task<IActionResult> HardDeleteWork(Guid workId, HardDeleteRequest request, CancellationToken cancellationToken)
    {
        return HardDeleteAsync(workId, "work", request, cancellationToken);
    }

    [HttpPost("parts/{partId:guid}/hard-delete")]
    public Task<IActionResult> HardDeletePart(Guid partId, HardDeleteRequest request, CancellationToken cancellationToken)
    {
        return HardDeleteAsync(partId, "part", request, cancellationToken);
    }

    private async Task<IActionResult> SoftDeleteAsync(
        Guid targetId,
        string targetKind,
        string? reason,
        CancellationToken cancellationToken)
    {
        var actor = authorization.GetActor(User);
        var (work, part) = await LoadTargetAsync(targetId, targetKind, true, cancellationToken);
        if (work is null) return NotFound();
        var guard = await deletionGuard.CheckDeleteAsync(actor, work, targetKind, "soft", cancellationToken, targetId);
        if (!guard.Allowed) return ApiProblem.Create(403, guard.Code!, guard.Reason!);
        var now = DateTimeOffset.UtcNow;
        if (targetKind == "work")
        {
            work.DeletedAt ??= now;
            work.DeletedBy = actor.UserId;
            work.DeleteReason = reason;
            work.UpdatedAt = now;
        }
        else
        {
            part!.DeletedAt ??= now;
            part.UpdatedAt = now;
        }

        AuditEventWriter.Add(db, actor.UserId, actor.RoleLabel, "soft_delete", targetKind, targetId, reason, now);
        await db.SaveChangesAsync(cancellationToken);
        return targetKind == "work"
            ? Ok(StudioMapper.Work(work, await VisiblePartCountAsync(work.Id, cancellationToken)))
            : Ok(StudioMapper.Part(part!));
    }

    private async Task<IActionResult> RestoreAsync(
        Guid targetId,
        string targetKind,
        CancellationToken cancellationToken)
    {
        var actor = authorization.GetActor(User);
        var (work, part) = await LoadTargetAsync(targetId, targetKind, true, cancellationToken);
        if (work is null) return NotFound();
        var denial = authorization.DeleteDenialCode(actor, work);
        if (denial is not null) return ApiProblem.Create(403, denial, "Недостаточно прав для восстановления.");
        if (targetKind == "work")
        {
            work.DeletedAt = null;
            work.DeletedBy = null;
            work.DeleteReason = null;
            work.UpdatedAt = DateTimeOffset.UtcNow;
        }
        else
        {
            if (work.DeletedAt is not null)
                return ApiProblem.Create(409, "work_deleted", "Сначала восстановите произведение.");
            var slugTaken = await db.Set<WorkPart>().AnyAsync(
                item => item.WorkId == part!.WorkId && item.Id != part.Id && item.Slug == part.Slug,
                cancellationToken);
            if (slugTaken)
                part!.Slug = await SlugGenerator.UniquePartSlugAsync(db, part.WorkId, part.Slug, part.Id, cancellationToken);
            part!.DeletedAt = null;
            part.UpdatedAt = DateTimeOffset.UtcNow;
        }

        AuditEventWriter.Add(db, actor.UserId, actor.RoleLabel, "restore", targetKind, targetId);
        await db.SaveChangesAsync(cancellationToken);
        return targetKind == "work"
            ? Ok(StudioMapper.Work(work, await VisiblePartCountAsync(work.Id, cancellationToken)))
            : Ok(StudioMapper.Part(part!));
    }

    private async Task<IActionResult> PreviewAsync(
        Guid targetId,
        string targetKind,
        DeletionPreviewRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Mode is not ("soft" or "hard"))
            return ApiProblem.Create(400, "invalid_mode", "Режим должен быть soft или hard.");
        var actor = authorization.GetActor(User);
        var (work, part) = await LoadTargetAsync(targetId, targetKind, true, cancellationToken);
        if (work is null) return NotFound();
        var guard = await deletionGuard.CheckDeleteAsync(actor, work, targetKind, request.Mode, cancellationToken, targetId);
        if (!guard.Allowed) return ApiProblem.Create(403, guard.Code!, guard.Reason!);
        var partIds = targetKind == "work"
            ? await db.Set<WorkPart>().Where(item => item.WorkId == targetId).Select(item => item.Id).ToListAsync(cancellationToken)
            : [targetId];
        var versionIds = await db.Set<WorkVersion>().Where(version => partIds.Contains(version.WorkPartId))
            .Select(version => version.Id).ToListAsync(cancellationToken);
        var imageIds = await db.Set<WorkVersionMedia>().Where(reference => versionIds.Contains(reference.WorkVersionId))
            .Select(reference => reference.MediaAssetId).Distinct().ToListAsync(cancellationToken);
        if (targetKind == "work" && work.CoverMediaId is { } coverId && !imageIds.Contains(coverId)) imageIds.Add(coverId);
        string? rawToken = null;
        DateTimeOffset? expiresAt = null;
        if (request.Mode == "hard")
        {
            rawToken = Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            expiresAt = DateTimeOffset.UtcNow.AddMinutes(10);
            db.Add(new DeletionConfirmation
            {
                Id = Guid.NewGuid(),
                TokenHash = HashToken(rawToken),
                UserId = actor.UserId,
                TargetKind = targetKind,
                TargetId = targetId,
                Mode = "hard",
                CreatedAt = DateTimeOffset.UtcNow,
                ExpiresAt = expiresAt.Value
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        var libraryEntries = await db.Set<LibraryEntry>().CountAsync(
            entry => entry.WorkId == work.Id, cancellationToken);
        return Ok(new DeletionPreviewDto(
            request.Mode, targetKind, targetId, targetKind == "work" ? work.Title : part!.Title,
            new DeletionImpactDto(partIds.Count, versionIds.Count, imageIds.Count, 0, libraryEntries),
            request.Mode == "hard", request.Mode == "hard" && work.PublishedAt is not null,
            rawToken, expiresAt,
            request.Mode == "hard"
                ? ["Удаление необратимо.", "Общие изображения удаляются только после исчезновения всех ссылок.", "Записи аудита и жалоб сохраняются."]
                : ["Произведение будет скрыто и может быть восстановлено."]));
    }

    private async Task<IActionResult> HardDeleteAsync(
        Guid targetId,
        string targetKind,
        HardDeleteRequest request,
        CancellationToken cancellationToken)
    {
        var actor = authorization.GetActor(User);
        var tokenHash = HashToken(request.ConfirmationToken ?? string.Empty);
        var (work, part) = await LoadTargetAsync(targetId, targetKind, false, cancellationToken);
        if (work is null)
        {
            var consumed = await db.Set<DeletionConfirmation>().AsNoTracking().SingleOrDefaultAsync(
                token => token.TokenHash == tokenHash && token.UserId == actor.UserId &&
                         token.TargetKind == targetKind && token.TargetId == targetId && token.ConsumedAt != null,
                cancellationToken);
            return consumed is not null
                ? Ok(new HardDeleteResponse(true, true))
                : NotFound();
        }

        var guard = await deletionGuard.CheckDeleteAsync(actor, work, targetKind, "hard", cancellationToken, targetId);
        if (!guard.Allowed) return ApiProblem.Create(403, guard.Code!, guard.Reason!);
        var confirmation = await db.Set<DeletionConfirmation>().SingleOrDefaultAsync(
            token => token.TokenHash == tokenHash && token.UserId == actor.UserId &&
                     token.TargetKind == targetKind && token.TargetId == targetId && token.Mode == "hard",
            cancellationToken);
        if (confirmation is null || confirmation.ExpiresAt <= DateTimeOffset.UtcNow || confirmation.FailedAttempts >= 5)
            return ApiProblem.Create(400, "invalid_confirmation", "Подтверждение недействительно или истекло.");
        if (confirmation.ConsumedAt is not null)
            return ApiProblem.Create(400, "invalid_confirmation", "Подтверждение уже использовано.");
        var objectTitle = targetKind == "work" ? work.Title : part!.Title;
        if (!string.Equals(request.ExactTitle, objectTitle, StringComparison.Ordinal))
        {
            confirmation.FailedAttempts++;
            await db.SaveChangesAsync(cancellationToken);
            return ApiProblem.Create(400, "title_mismatch", "Введённое название не совпадает точно.");
        }

        AuthOneTimeToken? reauthentication = null;
        if (work.PublishedAt is not null)
        {
            if (!string.IsNullOrWhiteSpace(request.ReauthToken))
            {
                reauthentication = await oneTimeTokens.FindValidAsync(
                    request.ReauthToken,
                    OneTimeTokenService.ReauthPurpose,
                    cancellationToken);
                if (reauthentication?.UserId != actor.UserId) reauthentication = null;
            }

            if (reauthentication is null)
            {
                var user = await userManager.FindByIdAsync(actor.UserId.ToString());
                if (user is null || string.IsNullOrEmpty(request.Password) ||
                    !await userManager.CheckPasswordAsync(user, request.Password))
                    return ApiProblem.Create(403, "reauthentication_required", "Требуется повторная аутентификация.");
            }
        }

        var now = DateTimeOffset.UtcNow;
        await using (var intentTransaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            if (reauthentication is not null && !await oneTimeTokens.ConsumeAsync(reauthentication, cancellationToken))
                return ApiProblem.Create(403, "reauthentication_required", "Токен повторной аутентификации недействителен.");
            if (targetKind == "work")
            {
                work.DeletedAt ??= now;
                work.DeletedBy = actor.UserId;
            }
            else
            {
                part!.DeletedAt ??= now;
                part.UpdatedAt = now;
            }

            confirmation.ConsumedAt = now;
            AuditEventWriter.Add(db, actor.UserId, actor.RoleLabel, "hard_delete_intent", targetKind, targetId, null, now);
            await db.SaveChangesAsync(cancellationToken);
            await intentTransaction.CommitAsync(cancellationToken);
        }

        guard = await deletionGuard.CheckDeleteAsync(actor, work, targetKind, "hard", cancellationToken, targetId);
        if (!guard.Allowed) return ApiProblem.Create(403, guard.Code!, guard.Reason!);

        await using var deleteTransaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var partIds = targetKind == "work"
            ? await db.Set<WorkPart>().Where(item => item.WorkId == targetId).Select(item => item.Id).ToListAsync(cancellationToken)
            : [targetId];
        var versionIds = await db.Set<WorkVersion>().Where(version => partIds.Contains(version.WorkPartId))
            .Select(version => version.Id).ToListAsync(cancellationToken);
        var candidateMediaIds = await db.Set<WorkVersionMedia>()
            .Where(reference => versionIds.Contains(reference.WorkVersionId))
            .Select(reference => reference.MediaAssetId).Distinct().ToListAsync(cancellationToken);
        if (targetKind == "work" && work.CoverMediaId is { } coverId && !candidateMediaIds.Contains(coverId))
            candidateMediaIds.Add(coverId);
        List<WorkSlugHistory> histories = [];
        if (targetKind == "work")
        {
            histories = await db.Set<WorkSlugHistory>().Where(history => history.WorkId == work.Id)
                .ToListAsync(cancellationToken);
            foreach (var slug in histories.Select(history => history.OldSlug).Append(work.Slug).Distinct(StringComparer.Ordinal))
            {
                if (!await db.Set<RemovedContentTombstone>().AnyAsync(
                        tombstone => tombstone.OriginalSlug == slug,
                        cancellationToken))
                    db.Add(new RemovedContentTombstone
                    {
                        Id = Guid.NewGuid(),
                        OriginalSlug = slug,
                        Kind = "work",
                        RemovedAt = now,
                        ActorRole = actor.RoleLabel
                    });
            }

            db.Remove(work);
        }
        else
        {
            db.Remove(part!);
        }

        await db.SaveChangesAsync(cancellationToken);
        if (candidateMediaIds.Count > 0)
        {
            var stillReferenced = await db.Set<WorkVersionMedia>()
                .Where(reference => candidateMediaIds.Contains(reference.MediaAssetId))
                .Select(reference => reference.MediaAssetId).Distinct().ToListAsync(cancellationToken);
            var stillCovering = await db.Set<Work>().Where(item => item.CoverMediaId != null &&
                                                                   candidateMediaIds.Contains(item.CoverMediaId.Value))
                .Select(item => item.CoverMediaId!.Value).Distinct().ToListAsync(cancellationToken);
            var orphanedIds = candidateMediaIds.Except(stillReferenced).Except(stillCovering).ToArray();
            var orphaned = await db.Set<MediaAsset>().Where(asset => orphanedIds.Contains(asset.Id))
                .ToListAsync(cancellationToken);
            foreach (var asset in orphaned)
            {
                if (asset.SourceType == MediaSourceType.ManagedS3 && !string.IsNullOrWhiteSpace(asset.StorageKey))
                    db.Add(new StorageCleanupTask
                    {
                        Id = Guid.NewGuid(),
                        MediaAssetId = asset.Id,
                        StorageKey = asset.StorageKey,
                        Status = "pending",
                        NextAttemptAt = now,
                        CreatedAt = now
                    });
                db.Remove(asset);
            }
        }

        AuditEventWriter.Add(db, actor.UserId, actor.RoleLabel, "hard_delete_completed", targetKind, targetId, null, now);
        await db.SaveChangesAsync(cancellationToken);
        await deleteTransaction.CommitAsync(cancellationToken);
        return Ok(new HardDeleteResponse(true, false));
    }

    private async Task<(Work? Work, WorkPart? Part)> LoadTargetAsync(
        Guid targetId,
        string targetKind,
        bool includeVersions,
        CancellationToken cancellationToken)
    {
        if (targetKind == "work")
        {
            IQueryable<Work> query = db.Set<Work>();
            if (includeVersions) query = query.Include(work => work.Parts).ThenInclude(part => part.Versions);
            var work = await query.SingleOrDefaultAsync(item => item.Id == targetId, cancellationToken);
            return (work, null);
        }

        IQueryable<WorkPart> partQuery = db.Set<WorkPart>().Include(part => part.Work);
        if (includeVersions) partQuery = partQuery.Include(part => part.Versions);
        var part = await partQuery.SingleOrDefaultAsync(item => item.Id == targetId, cancellationToken);
        return (part?.Work, part);
    }

    private Task<int> VisiblePartCountAsync(Guid workId, CancellationToken cancellationToken)
    {
        return db.Set<WorkPart>().CountAsync(part => part.WorkId == workId && part.DeletedAt == null, cancellationToken);
    }

    private static string HashToken(string token)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    private static string Base64UrlEncode(byte[] bytes)
    {
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
