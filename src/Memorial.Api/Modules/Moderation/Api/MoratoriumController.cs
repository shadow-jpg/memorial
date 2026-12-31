using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Identity.Domain;
using Memorial.Api.Modules.Moderation.Application;
using Memorial.Api.Modules.Moderation.Domain;
using Memorial.Api.Modules.Publishing.Application;
using Memorial.Api.Modules.Reading.Application;
using Memorial.Api.Shared.Api;
using Memorial.Api.Shared.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Moderation.Api;

[ApiController]
[Route("api/v1/moderation")]
public sealed class MoratoriumController(
    MemorialDbContext db,
    IMoratoriumService moratoriumService,
    IStudioAuthorization authorization,
    INotificationWriter notificationWriter,
    INotificationOutboxWriter outboxWriter,
    IWorkVisibilityIndexRebuilder indexRebuilder,
    ILogger<MoratoriumController> logger) : ControllerBase
{
    [Authorize(Policy = AuthorizationPolicies.ModerationPolicy)]
    [HttpGet("moratoriums")]
    public async Task<IActionResult> List(
        [FromQuery] bool activeOnly = false,
        [FromQuery] string? targetType = null,
        [FromQuery] string? targetId = null,
        CancellationToken cancellationToken = default)
    {
        string? normalizedTargetType = null;
        if (!string.IsNullOrWhiteSpace(targetType))
        {
            try
            {
                normalizedTargetType = MoratoriumService.NormalizeTargetType(targetType);
            }
            catch (MoratoriumValidationException exception)
            {
                return ValidationProblem(exception);
            }
        }

        Guid? parsedTargetId = null;
        if (!string.IsNullOrWhiteSpace(targetId))
        {
            if (!Guid.TryParse(targetId, out var parsed))
                return ApiProblem.Create(400, "invalid_target_id", "targetId должен быть GUID.");
            parsedTargetId = parsed;
        }

        var now = DateTimeOffset.UtcNow;
        var query = db.Set<Moratorium>().AsNoTracking().AsQueryable();
        if (activeOnly)
        {
            query = query.Where(item => item.LiftedAt == null && item.ExpiredProcessedAt == null &&
                (item.IsIndefinite || (item.EndsAt != null && item.EndsAt > now)));
        }

        if (normalizedTargetType is not null) query = query.Where(item => item.TargetType == normalizedTargetType);
        if (parsedTargetId is not null) query = query.Where(item => item.TargetId == parsedTargetId);
        var moratoriums = await query.OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id)
            .Take(200).ToListAsync(cancellationToken);
        var ids = moratoriums.Select(item => item.Id).ToArray();
        var histories = await db.Set<MoratoriumHistoryEntry>().AsNoTracking()
            .Where(item => ids.Contains(item.MoratoriumId)).ToListAsync(cancellationToken);
        var grouped = histories.GroupBy(item => item.MoratoriumId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<MoratoriumHistoryEntry>)group.ToArray());
        return Ok(moratoriums.Select(item => ToDto(item, now, grouped.GetValueOrDefault(item.Id) ?? [])).ToArray());
    }

    [Authorize]
    [HttpGet("moratoriums/mine")]
    public async Task<ActionResult<AuthorMoratoriumDto[]>> Mine(CancellationToken cancellationToken)
    {
        var userId = authorization.GetActor(User).UserId;
        var ownedWorkIds = db.Set<Work>().Where(work => work.OwnerUserId == userId).Select(work => work.Id);
        var now = DateTimeOffset.UtcNow;
        var items = await db.Set<Moratorium>().AsNoTracking().Where(item => ownedWorkIds.Contains(item.WorkId))
            .OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Take(50)
            .ToListAsync(cancellationToken);
        return Ok(items.Select(item => ToAuthorDto(item, now)).ToArray());
    }

    [Authorize(Policy = AuthorizationPolicies.ModerationPolicy)]
    [HttpGet("moratoriums/{id:guid}")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var dto = await GetDtoAsync(id, cancellationToken);
        return dto is null ? NotFound() : Ok(dto);
    }

    [Authorize(Policy = AuthorizationPolicies.ModerationPolicy)]
    [HttpPost("moratoriums")]
    public async Task<IActionResult> Create(CreateMoratoriumRequest request, CancellationToken cancellationToken)
    {
        var actor = authorization.GetActor(User);
        var key = Request.Headers["Idempotency-Key"].ToString().Trim();
        if (key.Length > 200) key = key[..200];
        if (key.Length > 0)
        {
            var existing = await db.Set<Moratorium>().AsNoTracking()
                .SingleOrDefaultAsync(item => item.CreatedBy == actor.UserId && item.IdempotencyKey == key,
                    cancellationToken);
            if (existing is not null) return Ok(await GetDtoAsync(existing.Id, cancellationToken));
        }

        var now = DateTimeOffset.UtcNow;
        Moratorium moratorium;
        try
        {
            moratorium = await moratoriumService.CreateCoreAsync(db, request.TargetType ?? string.Empty,
                request.TargetId, request.ReasonCode ?? string.Empty, request.ReasonText ?? string.Empty,
                request.InternalNote, request.DurationHours, request.IsIndefinite == true, request.WorkVersionId,
                request.StartsAt ?? now, actor.UserId, actor.RoleLabel, cancellationToken);
        }
        catch (MoratoriumValidationException exception)
        {
            return ValidationProblem(exception);
        }

        moratorium.IdempotencyKey = key.Length == 0 ? null : key;
        AuditEventWriter.Add(db, actor.UserId, actor.RoleLabel, "moratorium.created", "moratorium", moratorium.Id,
            moratorium.ReasonCode, now);
        await NotifyOwnerAsync(moratorium, "created", null, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        var dto = await GetDtoAsync(moratorium.Id, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = moratorium.Id }, dto);
    }

    [Authorize(Policy = AuthorizationPolicies.ModerationPolicy)]
    [HttpPost("moratoriums/{id:guid}/lift")]
    public async Task<IActionResult> Lift(Guid id, LiftMoratoriumRequest request, CancellationToken cancellationToken)
    {
        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length == 0) return ApiProblem.Create(400, "lift_reason_required", "Причина снятия обязательна.");
        var existing = await db.Set<Moratorium>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == id,
            cancellationToken);
        if (existing is null) return NotFound();
        if (existing.LiftedAt is not null) return Ok(await GetDtoAsync(id, cancellationToken));

        var actor = authorization.GetActor(User);
        var now = DateTimeOffset.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var lifted = await moratoriumService.LiftCoreAsync(db, id, reason, actor.UserId, actor.RoleLabel, now,
            cancellationToken);
        if (!lifted) return Ok(await GetDtoAsync(id, cancellationToken));
        var moratorium = await db.Set<Moratorium>().SingleAsync(item => item.Id == id, cancellationToken);
        await MarkForReindexAsync(moratorium.WorkId, cancellationToken);
        AuditEventWriter.Add(db, actor.UserId, actor.RoleLabel, "moratorium.lifted", "moratorium", id, reason, now);
        await NotifyOwnerAsync(moratorium, "lifted", null, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await TryRebuildAsync(moratorium.WorkId, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Ok(await GetDtoAsync(id, cancellationToken));
    }

    [Authorize(Policy = AuthorizationPolicies.ModerationPolicy)]
    [HttpPost("moratoriums/{id:guid}/extend")]
    public async Task<IActionResult> Extend(
        Guid id,
        ExtendMoratoriumRequest request,
        CancellationToken cancellationToken)
    {
        var moratorium = await db.Set<Moratorium>().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (moratorium is null) return NotFound();
        if (moratorium.LiftedAt is not null)
            return ApiProblem.Create(409, "moratorium_not_active", "Снятый мораторий нельзя продлить.");
        string reason;
        double hours;
        var indefinite = request.IsIndefinite == true;
        try
        {
            reason = MoratoriumService.NormalizeReasonText(request.ReasonText);
            hours = MoratoriumService.ValidateDuration(request.DurationHours, indefinite);
        }
        catch (MoratoriumValidationException exception)
        {
            return ValidationProblem(exception);
        }

        var actor = authorization.GetActor(User);
        var now = DateTimeOffset.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var history = new MoratoriumHistoryEntry
        {
            Id = Guid.NewGuid(),
            MoratoriumId = id,
            EventType = "extended",
            ActorUserId = actor.UserId,
            OccurredAt = now,
            ReasonCode = moratorium.ReasonCode,
            Note = reason,
            OldEndsAt = moratorium.EndsAt,
            NewEndsAt = indefinite ? null : now.AddHours(hours),
            IsIndefinite = indefinite
        };
        moratorium.EndsAt = history.NewEndsAt;
        moratorium.IsIndefinite = indefinite;
        moratorium.ExpiredProcessedAt = null;
        db.Add(history);
        await MarkForReindexAsync(moratorium.WorkId, cancellationToken);
        AuditEventWriter.Add(db, actor.UserId, actor.RoleLabel, "moratorium.extended", "moratorium", id, reason, now);
        await NotifyOwnerAsync(moratorium, "extended", history.Id, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await TryRebuildAsync(moratorium.WorkId, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Ok(await GetDtoAsync(id, cancellationToken));
    }

    [Authorize(Policy = AuthorizationPolicies.ModerationPolicy)]
    [HttpPost("moratoriums/{id:guid}/reason")]
    public async Task<IActionResult> ChangeReason(
        Guid id,
        ChangeMoratoriumReasonRequest request,
        CancellationToken cancellationToken)
    {
        var moratorium = await db.Set<Moratorium>().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (moratorium is null) return NotFound();
        string reasonCode;
        string reasonText;
        try
        {
            reasonCode = MoratoriumService.NormalizeReasonCode(request.ReasonCode);
            reasonText = MoratoriumService.NormalizeReasonText(request.ReasonText);
        }
        catch (MoratoriumValidationException exception)
        {
            return ValidationProblem(exception);
        }

        var actor = authorization.GetActor(User);
        var now = DateTimeOffset.UtcNow;
        moratorium.ReasonCode = reasonCode;
        moratorium.ReasonText = reasonText;
        db.Add(new MoratoriumHistoryEntry
        {
            Id = Guid.NewGuid(),
            MoratoriumId = id,
            EventType = "reasonChanged",
            ActorUserId = actor.UserId,
            OccurredAt = now,
            ReasonCode = reasonCode,
            Note = reasonText,
            OldEndsAt = moratorium.EndsAt,
            NewEndsAt = moratorium.EndsAt,
            IsIndefinite = moratorium.IsIndefinite
        });
        AuditEventWriter.Add(db, actor.UserId, actor.RoleLabel, "moratorium.reasonChanged", "moratorium", id,
            reasonCode, now);
        await db.SaveChangesAsync(cancellationToken);
        return Ok(await GetDtoAsync(id, cancellationToken));
    }

    [Authorize]
    [HttpPost("moratoriums/{id:guid}/appeal")]
    public async Task<IActionResult> Appeal(
        Guid id,
        CreateModerationAppealRequest request,
        CancellationToken cancellationToken)
    {
        var text = request.Text?.Trim() ?? string.Empty;
        if (text.Length is < 10 or > 3000)
            return ApiProblem.Create(400, "invalid_appeal_text", "Текст апелляции должен содержать от 10 до 3000 символов.");
        var moratorium = await db.Set<Moratorium>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == id,
            cancellationToken);
        if (moratorium is null) return NotFound();
        var actor = authorization.GetActor(User);
        var work = await db.Set<Work>().AsNoTracking().Include(item => item.Author)
            .SingleAsync(item => item.Id == moratorium.WorkId, cancellationToken);
        if (work.OwnerUserId != actor.UserId && (work.IsMemorial || work.Author.UserId != actor.UserId))
            return ApiProblem.Create(403, "not_owner", "Апелляцию может подать только владелец произведения.");
        var existing = await db.Set<ModerationAppeal>().AsNoTracking().SingleOrDefaultAsync(item =>
            item.MoratoriumId == id && item.AppellantUserId == actor.UserId && item.Status == "pending",
            cancellationToken);
        if (existing is not null) return Accepted(ToAppealResponse(existing));
        var now = DateTimeOffset.UtcNow;
        var appeal = new ModerationAppeal
        {
            Id = Guid.NewGuid(),
            MoratoriumId = id,
            AppellantUserId = actor.UserId,
            Text = text,
            Status = "pending",
            CreatedAt = now
        };
        db.Add(appeal);
        AuditEventWriter.Add(db, actor.UserId, actor.RoleLabel, "moratorium.appealSubmitted", "moratoriumAppeal",
            appeal.Id, null, now);
        await db.SaveChangesAsync(cancellationToken);
        return Accepted(ToAppealResponse(appeal));
    }

    [Authorize(Policy = AuthorizationPolicies.ModerationPolicy)]
    [HttpGet("moratorium-appeals")]
    public async Task<IActionResult> Appeals([FromQuery] string? status, CancellationToken cancellationToken)
    {
        var normalizedStatus = status?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(normalizedStatus) && normalizedStatus is not ("pending" or "accepted" or "rejected"))
            return ApiProblem.Create(400, "invalid_appeal_status", "Неизвестный статус апелляции.");
        var query = db.Set<ModerationAppeal>().AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(normalizedStatus)) query = query.Where(item => item.Status == normalizedStatus);
        var appeals = await query.OrderBy(item => item.CreatedAt).ThenBy(item => item.Id).Take(200)
            .ToListAsync(cancellationToken);
        return Ok(appeals.Select(ToAppealDto).ToArray());
    }

    [Authorize(Policy = AuthorizationPolicies.ModerationPolicy)]
    [HttpPost("moratorium-appeals/{appealId:guid}/resolve")]
    public async Task<IActionResult> ResolveAppeal(
        Guid appealId,
        ResolveModerationAppealRequest request,
        CancellationToken cancellationToken)
    {
        var decision = request.Decision?.Trim().ToLowerInvariant();
        var note = request.Note?.Trim() ?? string.Empty;
        if (decision is not ("accepted" or "rejected"))
            return ApiProblem.Create(400, "invalid_appeal_decision", "Решение должно быть accepted или rejected.");
        if (note.Length == 0) return ApiProblem.Create(400, "reviewer_note_required", "Комментарий reviewer обязателен.");
        var appeal = await db.Set<ModerationAppeal>().SingleOrDefaultAsync(item => item.Id == appealId,
            cancellationToken);
        if (appeal is null) return NotFound();
        if (appeal.Status != "pending")
            return ApiProblem.Create(409, "appeal_already_resolved", "Апелляция уже рассмотрена.");

        var actor = authorization.GetActor(User);
        var now = DateTimeOffset.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var moratorium = await db.Set<Moratorium>().SingleAsync(item => item.Id == appeal.MoratoriumId,
            cancellationToken);
        if (decision == "accepted")
        {
            await moratoriumService.LiftCoreAsync(db, moratorium.Id, note, actor.UserId, actor.RoleLabel, now,
                cancellationToken);
            var ledgerEntries = await db.Set<UserReputationLedgerEntry>().Where(item =>
                item.SourceKind == "moratorium" && item.SourceRecordId == moratorium.Id && !item.Reversed)
                .ToListAsync(cancellationToken);
            foreach (var entry in ledgerEntries) entry.Reversed = true;
            await MarkForReindexAsync(moratorium.WorkId, cancellationToken);
        }

        appeal.Status = decision;
        appeal.ReviewedByUserId = actor.UserId;
        appeal.ReviewedAt = now;
        appeal.ReviewerNote = note;
        AuditEventWriter.Add(db, actor.UserId, actor.RoleLabel, "moratorium.appealResolved", "moratoriumAppeal",
            appeal.Id, decision, now);
        await notificationWriter.NotifyUserAsync(db, appeal.AppellantUserId, "moratorium",
            decision == "accepted" ? "Апелляция принята" : "Апелляция отклонена", note, "/studio",
            moratorium.WorkId, $"moratorium-appeal:{appeal.Id}:resolved", now, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        if (decision == "accepted") await TryRebuildAsync(moratorium.WorkId, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Ok(ToAppealDto(appeal));
    }

    private async Task<MoratoriumDto?> GetDtoAsync(Guid id, CancellationToken cancellationToken)
    {
        var moratorium = await db.Set<Moratorium>().AsNoTracking().Include(item => item.History)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        return moratorium is null ? null : ToDto(moratorium, DateTimeOffset.UtcNow, moratorium.History);
    }

    private async Task MarkForReindexAsync(Guid workId, CancellationToken cancellationToken)
    {
        var work = await db.Set<Work>().SingleAsync(item => item.Id == workId, cancellationToken);
        work.IsSearchIndexVisible = false;
        work.PendingVisibilityReindex = true;
    }

    private async Task TryRebuildAsync(Guid workId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            await indexRebuilder.RebuildWorkIndexAsync(workId, now, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("Visibility reindex failed for {WorkId}: {ExceptionType}", workId,
                exception.GetType().Name);
        }
    }

    private async Task NotifyOwnerAsync(
        Moratorium moratorium,
        string eventKind,
        Guid? historyId,
        CancellationToken cancellationToken)
    {
        var work = await db.Set<Work>().AsNoTracking().Include(item => item.Author)
            .SingleAsync(item => item.Id == moratorium.WorkId, cancellationToken);
        var ownerId = work.OwnerUserId ?? work.Author.UserId;
        if (ownerId is null) return;
        var now = DateTimeOffset.UtcNow;
        var part = moratorium.TargetType == "part";
        var deadline = moratorium.IsIndefinite
            ? "Пока не сниму — без установленного срока"
            : $"до {moratorium.EndsAt:O}";
        var (title, body, dedupKey) = eventKind switch
        {
            "created" => (part ? "Временная приостановка доступа к главе" : "Временная приостановка доступа к произведению",
                $"{moratorium.ReasonText}\n{deadline}", $"moratorium:created:{moratorium.Id}"),
            "lifted" => ("Мораторий снят", moratorium.LiftReason ?? "Ограничение снято модератором.",
                $"moratorium:lifted:{moratorium.Id}"),
            _ => ("Срок моратория изменён", $"{moratorium.ReasonText}\n{deadline}",
                $"moratorium:extended:{historyId}")
        };
        await notificationWriter.NotifyUserAsync(db, ownerId.Value, "moratorium", title, body, "/studio", work.Id,
            dedupKey, now, cancellationToken);
        var owner = await db.Set<ApplicationUser>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == ownerId,
            cancellationToken);
        if (!string.IsNullOrWhiteSpace(owner?.Email))
        {
            await outboxWriter.EnqueueAsync(db, owner.Email, title, body, "moratorium",
                $"outbox:{dedupKey}", now, null, cancellationToken);
        }
    }

    private static ObjectResult ValidationProblem(MoratoriumValidationException exception)
    {
        return ApiProblem.Create(exception.Code == "moratorium_target_not_found" ? 404 : 400, exception.Code,
            exception.Message);
    }

    private static ModerationAppealAcceptedResponse ToAppealResponse(ModerationAppeal appeal)
    {
        return new ModerationAppealAcceptedResponse(appeal.Id, appeal.Status, "Апелляция принята к рассмотрению.");
    }

    private static ModerationAppealDto ToAppealDto(ModerationAppeal appeal)
    {
        return new ModerationAppealDto(appeal.Id, appeal.MoratoriumId, appeal.AppellantUserId, appeal.Text,
            appeal.Status, appeal.CreatedAt, appeal.ReviewedByUserId, appeal.ReviewedAt, appeal.ReviewerNote);
    }

    private static string Status(Moratorium moratorium, DateTimeOffset utcNow)
    {
        if (moratorium.LiftedAt is not null) return "lifted";
        if (moratorium.ExpiredProcessedAt is not null) return "expired";
        return moratorium.IsIndefinite || (moratorium.EndsAt is not null && moratorium.EndsAt > utcNow)
            ? "active"
            : "expired";
    }

    private static MoratoriumDto ToDto(
        Moratorium moratorium,
        DateTimeOffset utcNow,
        IReadOnlyList<MoratoriumHistoryEntry> history)
    {
        return new MoratoriumDto(moratorium.Id, moratorium.TargetType, moratorium.TargetId, moratorium.WorkId,
            moratorium.WorkVersionId, moratorium.ReasonCode, moratorium.ReasonText, moratorium.InternalNote,
            moratorium.CreatedBy, moratorium.CreatedAt, moratorium.StartsAt, moratorium.EndsAt,
            moratorium.IsIndefinite, moratorium.LiftedBy, moratorium.LiftedAt, moratorium.LiftReason,
            Status(moratorium, utcNow), history.OrderBy(item => item.OccurredAt).ThenBy(item => item.Id)
                .Select(item => new MoratoriumHistoryDto(item.Id, item.EventType, item.ActorUserId, item.OccurredAt,
                    item.ReasonCode, item.Note, item.OldEndsAt, item.NewEndsAt, item.IsIndefinite)).ToArray());
    }

    private static AuthorMoratoriumDto ToAuthorDto(Moratorium moratorium, DateTimeOffset utcNow)
    {
        return new AuthorMoratoriumDto(moratorium.Id, moratorium.TargetType, moratorium.TargetId, moratorium.WorkId,
            moratorium.WorkVersionId, moratorium.ReasonCode, moratorium.ReasonText, moratorium.CreatedAt,
            moratorium.StartsAt, moratorium.EndsAt, moratorium.IsIndefinite, moratorium.LiftedAt,
            moratorium.LiftReason, Status(moratorium, utcNow));
    }
}
