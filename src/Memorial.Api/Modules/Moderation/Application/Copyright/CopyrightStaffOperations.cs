using System.Globalization;
using System.Text.RegularExpressions;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Identity.Domain;
using Memorial.Api.Modules.Moderation.Domain;
using Memorial.Api.Modules.Moderation.Domain.Copyright;
using Memorial.Api.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Moderation.Application.Copyright;

public sealed class CopyrightStaffOperations(
    MemorialDbContext db,
    IMoratoriumService moratoriums,
    IWorkVisibilityIndexRebuilder indexRebuilder,
    CopyrightNotificationService notifications)
{
    public async Task<CopyrightCommandOutcome> WorkflowAsync(CopyrightCommandContext context, WorkflowCommandRequest request, CancellationToken ct)
    {
        var action = request.Action?.Trim();
        if (action is not ("requestInformation" or "beginReview" or "reject" or "close" or "notifyAuthor"))
            return CopyrightCommandOutcome.Error(400, "invalid_workflow_action", "Неизвестное действие workflow.");
        var note = request.Note?.Trim() ?? string.Empty;
        if (action is "requestInformation" or "reject" && note.Length == 0)
            return CopyrightCommandOutcome.Error(400, "note_required", "Пояснение обязательно.");
        var item = context.Case;
        item.LastDecisionByUserId = context.StaffUserId;
        CaseEvent caseEvent;
        switch (action)
        {
            case "requestInformation":
                item.CaseStatus = CaseStatus.NeedsInformation;
                var missing = string.Join("\n", request.MissingItems ?? []);
                caseEvent = AddEvent(context, "informationRequested", note, missing);
                await notifications.NotifyClaimantAsync(item.Id, $"Нужны сведения по делу {item.PublicCaseNumber}",
                    $"{note}\n{missing}\nОтветьте через страницу дела {item.PublicCaseNumber}.",
                    $"workflow-info:{caseEvent.Id}", context.UtcNow, ct);
                break;
            case "beginReview":
                item.CaseStatus = CaseStatus.InReview;
                caseEvent = AddEvent(context, "reviewStarted", string.IsNullOrEmpty(note) ? "Материалы приняты в рассмотрение" : Mask(note), null);
                break;
            case "reject":
                item.CaseStatus = CaseStatus.Closed;
                item.Resolution = CaseResolution.Rejected;
                var targets = await db.Set<CaseTarget>().Where(x => x.CaseId == item.Id).ToListAsync(ct);
                var hadRestriction = targets.Any(IsBlocking);
                foreach (var target in targets)
                {
                    target.Action = hadRestriction ? CaseTargetAction.Reinstated : CaseTargetAction.None;
                    if (target.LinkedMoratoriumId is not null)
                        await moratoriums.LiftCoreAsync(db, target.LinkedMoratoriumId.Value, note,
                            context.StaffUserId, "legalReviewer", context.UtcNow, ct);
                }
                item.TargetAction = hadRestriction ? CaseTargetAction.Reinstated : CaseTargetAction.None;
                caseEvent = AddEvent(context, "caseRejected", Mask(note), null);
                await notifications.NotifyClaimantAsync(item.Id, $"Решение по делу {item.PublicCaseNumber}",
                    $"Жалоба отклонена: {note}\nВы можете подать апелляцию через страницу дела.",
                    $"case-rejected:{caseEvent.Id}", context.UtcNow, ct);
                await ReindexAsync(targets, context.UtcNow, ct);
                break;
            case "close":
                item.CaseStatus = CaseStatus.Closed;
                caseEvent = AddEvent(context, "caseClosed", string.IsNullOrEmpty(note) ? "Дело закрыто" : Mask(note), null);
                break;
            default:
                caseEvent = AddEvent(context, "authorNotified", "Автору направлено уведомление по делу", null);
                await notifications.NotifyAuthorRestrictionAsync(item, caseEvent,
                    string.IsNullOrEmpty(note) ? "Уведомление по рассмотрению жалобы" : note, context.UtcNow, ct);
                break;
        }

        Audit(context, $"copyright.workflow.{action}");
        return CopyrightCommandOutcome.Ok();
    }

    public async Task<CopyrightCommandOutcome> RestrictionAsync(CopyrightCommandContext context, RestrictionCommandRequest request, CancellationToken ct)
    {
        var mode = request.Mode?.Trim();
        if (mode is not ("temporaryDisable" or "legalHold" or "restoreTarget" or "clearLegalHold" or "temporaryMoratorium"))
            return CopyrightCommandOutcome.Error(400, "invalid_restriction_mode", "Неизвестный режим ограничения.");
        var reason = request.ReasonText?.Trim() ?? string.Empty;
        if (reason.Length < 5)
            return CopyrightCommandOutcome.Error(400, "reason_required", "Обоснование должно содержать не менее 5 символов.");
        Guid? selectedId = null;
        if (!string.IsNullOrWhiteSpace(request.CaseTargetId))
        {
            if (!Guid.TryParse(request.CaseTargetId, out var parsed))
                return CopyrightCommandOutcome.Error(400, "invalid_case_target", "Некорректный идентификатор цели.");
            selectedId = parsed;
        }

        var item = context.Case;
        var targets = await db.Set<CaseTarget>().Where(x => x.CaseId == item.Id &&
            (selectedId == null || x.Id == selectedId)).ToListAsync(ct);
        if (targets.Count == 0)
            return CopyrightCommandOutcome.Error(400, "invalid_case_target", "Цель не принадлежит этому делу.");
        item.LastDecisionByUserId = context.StaffUserId;
        CaseEvent caseEvent;
        switch (mode)
        {
            case "temporaryDisable":
                foreach (var target in targets) target.Action = CaseTargetAction.TemporarilyDisabled;
                item.TargetAction = CaseTargetAction.TemporarilyDisabled;
                if (item.CaseStatus == CaseStatus.Closed)
                {
                    item.CaseStatus = CaseStatus.InReview;
                    item.Resolution = CaseResolution.None;
                }
                caseEvent = AddEvent(context, "targetTemporarilyDisabled", "Временно ограничен доступ к материалу", Mask(reason));
                await notifications.NotifyAuthorRestrictionAsync(item, caseEvent, reason, context.UtcNow, ct);
                break;
            case "temporaryMoratorium":
                try
                {
                    foreach (var target in targets)
                    {
                        var moratorium = await moratoriums.CreateCoreAsync(db, target.TargetType, target.TargetId,
                            request.ReasonCode ?? "rights-claim", reason, $"Copyright case {item.PublicCaseNumber}",
                            request.DurationHours, request.IsIndefinite == true, target.WorkVersionId,
                            context.UtcNow, context.StaffUserId, "legalReviewer", ct);
                        target.LinkedMoratoriumId = moratorium.Id;
                        target.Action = CaseTargetAction.TemporarilyDisabled;
                    }
                }
                catch (MoratoriumValidationException exception)
                {
                    return CopyrightCommandOutcome.Error(
                        exception.Code == "moratorium_target_not_found" ? 404 : 400, exception.Code, exception.Message);
                }
                item.TargetAction = CaseTargetAction.TemporarilyDisabled;
                caseEvent = AddEvent(context, "temporaryMoratoriumCreated", "Установлен временный мораторий по жалобе", Mask(reason));
                await notifications.NotifyAuthorRestrictionAsync(item, caseEvent, reason, context.UtcNow, ct);
                break;
            case "legalHold":
                if (string.IsNullOrWhiteSpace(request.Territory))
                    return CopyrightCommandOutcome.Error(400, "legal_hold_fields_required", "Территория LegalHold обязательна.");
                DateTimeOffset reviewBy;
                if (string.IsNullOrWhiteSpace(request.ReviewBy)) reviewBy = context.UtcNow.AddDays(30);
                else if (!DateTimeOffset.TryParse(request.ReviewBy, CultureInfo.InvariantCulture,
                             DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out reviewBy))
                    return CopyrightCommandOutcome.Error(400, "invalid_review_date", "Некорректная дата пересмотра LegalHold.");
                foreach (var target in targets)
                {
                    db.Add(new LegalHold
                    {
                        Id = Guid.NewGuid(),
                        CaseId = item.Id,
                        TargetType = target.TargetType,
                        TargetId = target.TargetId,
                        WorkId = target.WorkId,
                        Basis = string.IsNullOrWhiteSpace(request.LegalBasis) ? reason : request.LegalBasis.Trim(),
                        Territory = request.Territory.Trim(),
                        ReviewBy = reviewBy,
                        StartsAt = context.UtcNow,
                        CreatedBy = context.StaffUserId
                    });
                    target.Action = CaseTargetAction.Disabled;
                }
                item.TargetAction = CaseTargetAction.Disabled;
                caseEvent = AddEvent(context, "legalHoldCreated", "Установлено правовое удержание материала", Mask(reason));
                await notifications.NotifyAuthorRestrictionAsync(item, caseEvent, reason, context.UtcNow, ct);
                break;
            case "clearLegalHold":
                var targetIds = targets.Select(x => x.TargetId).ToArray();
                var holds = await db.Set<LegalHold>().Where(x => x.CaseId == item.Id && x.LiftedAt == null &&
                    targetIds.Contains(x.TargetId)).ToListAsync(ct);
                foreach (var hold in holds)
                {
                    hold.LiftedAt = context.UtcNow;
                    hold.LiftedBy = context.StaffUserId;
                    hold.LiftReason = reason;
                }
                caseEvent = AddEvent(context, "legalHoldCleared", "Правовое удержание снято", Mask(reason));
                break;
            default:
                var targetIdsForRestore = targets.Select(x => x.TargetId).ToArray();
                var ownHold = await db.Set<LegalHold>().AnyAsync(x => x.CaseId == item.Id && x.LiftedAt == null &&
                    targetIdsForRestore.Contains(x.TargetId), ct);
                if (ownHold)
                    return CopyrightCommandOutcome.Error(409, "legal_hold_still_active",
                        "Сначала снимите LegalHold отдельным действием с указанием причины.");
                foreach (var target in targets)
                {
                    target.Action = CaseTargetAction.Reinstated;
                    if (target.LinkedMoratoriumId is not null)
                        await moratoriums.LiftCoreAsync(db, target.LinkedMoratoriumId.Value, reason,
                            context.StaffUserId, "legalReviewer", context.UtcNow, ct);
                }
                RecalculateTargetAction(item);
                caseEvent = AddEvent(context, "targetReinstated", "Ограничение доступа по делу снято", Mask(reason));
                await notifications.NotifyAuthorAsync(item.Id, $"Восстановление по делу {item.PublicCaseNumber}",
                    $"Ограничение по делу {item.PublicCaseNumber} снято: {reason}",
                    $"target-restored:{caseEvent.Id}", context.UtcNow, ct);
                break;
        }

        Audit(context, $"copyright.restriction.{mode}");
        await ReindexAsync(targets, context.UtcNow, ct);
        return CopyrightCommandOutcome.Ok();
    }

    public async Task<CopyrightCommandOutcome> CounterNoticeReviewAsync(
        CopyrightCommandContext context, CounterNoticeReviewCommandRequest request, CancellationToken ct)
    {
        if (!Guid.TryParse(request.CounterNoticeId, out var counterNoticeId))
            return CopyrightCommandOutcome.Error(400, "invalid_counter_notice", "Некорректный идентификатор возражения.");
        var counterNotice = await db.Set<CounterNotice>().SingleOrDefaultAsync(
            x => x.Id == counterNoticeId && x.CaseId == context.Case.Id, ct);
        if (counterNotice is null)
            return CopyrightCommandOutcome.Error(404, "counter_notice_not_found", "Возражение не найдено в этом деле.");
        var action = request.Action?.Trim();
        var note = request.Note?.Trim() ?? string.Empty;
        if (action is not ("requestInfo" or "forward" or "reportCourtAction" or "reject"))
            return CopyrightCommandOutcome.Error(400, "invalid_counter_notice_action", "Неизвестное действие проверки возражения.");
        if (action is "requestInfo" or "reportCourtAction" or "reject" && note.Length == 0)
            return CopyrightCommandOutcome.Error(400, "note_required", "Пояснение обязательно.");
        var item = context.Case;
        item.LastDecisionByUserId = context.StaffUserId;
        CaseEvent caseEvent;
        switch (action)
        {
            case "requestInfo":
                counterNotice.Status = CounterNoticeStatus.NeedsInformation;
                caseEvent = AddEvent(context, "counterNoticeInformationRequested", "По возражению запрошены сведения", Mask(note));
                await notifications.NotifyAuthorAsync(item.Id, $"Возражение по делу {item.PublicCaseNumber}",
                    note, $"counter-info:{caseEvent.Id}", context.UtcNow, ct);
                break;
            case "forward":
                if (counterNotice.ForwardedAt is not null)
                    return CopyrightCommandOutcome.Error(409, "counter_notice_already_forwarded", "Возражение уже передано заявителю.");
                counterNotice.Status = CounterNoticeStatus.Forwarded;
                counterNotice.ForwardedAt = context.UtcNow;
                if (item.JurisdictionProfile == "dmca")
                {
                    counterNotice.EarliestReinstatementDate = BusinessCalendar.AddBusinessDays(context.UtcNow, 10);
                    counterNotice.LatestReinstatementDate = BusinessCalendar.AddBusinessDays(context.UtcNow, 14);
                }
                caseEvent = AddEvent(context, "counterNoticeForwarded", "Возражение автора передано заявителю", counterNotice.Id.ToString());
                var window = counterNotice.EarliestReinstatementDate is null
                    ? "Автоматический срок DMCA для этой юрисдикции не установлен."
                    : $"Окно восстановления: не ранее {counterNotice.EarliestReinstatementDate:O} и не позднее {counterNotice.LatestReinstatementDate:O} UTC. При судебном иске необходимо надлежащее уведомление.";
                await notifications.NotifyClaimantAsync(item.Id, $"Возражение по делу {item.PublicCaseNumber}",
                    $"Автор подал возражение:\n\n{counterNotice.ObjectionText}\n\n{window}",
                    $"counter-forwarded:{caseEvent.Id}:claimant", context.UtcNow, ct);
                await notifications.NotifyAuthorAsync(item.Id, $"Возражение передано по делу {item.PublicCaseNumber}",
                    window, $"counter-forwarded:{caseEvent.Id}:author", context.UtcNow, ct);
                break;
            case "reportCourtAction":
                ApplyCourtAction(context, note, note);
                caseEvent = AddEvent(context, "courtActionReported", "Получено уведомление о судебном разбирательстве", Mask(note));
                break;
            default:
                counterNotice.Status = CounterNoticeStatus.Rejected;
                item.Resolution = CaseResolution.AccessDisabled;
                caseEvent = AddEvent(context, "counterNoticeRejected", "Возражение отклонено", Mask(note));
                await notifications.NotifyPartiesAsync(item, $"Решение по возражению {item.PublicCaseNumber}",
                    note, $"counter-rejected:{caseEvent.Id}", context.UtcNow, ct);
                break;
        }

        Audit(context, $"copyright.counterNotice.{action}");
        return CopyrightCommandOutcome.Ok();
    }

    public async Task<CopyrightCommandOutcome> CourtActionAsync(CopyrightCommandContext context, CourtActionCommandRequest request, CancellationToken ct)
    {
        var reference = request.Reference?.Trim() ?? string.Empty;
        if (reference.Length == 0) return CopyrightCommandOutcome.Error(400, "reference_required", "Реквизиты судебного уведомления обязательны.");
        context.Case.LastDecisionByUserId = context.StaffUserId;
        ApplyCourtAction(context, reference, request.Notes);
        AddEvent(context, "courtActionReported", "Получено уведомление о судебном разбирательстве", Mask(reference));
        await notifications.NotifyPartiesAsync(context.Case, $"Судебное уведомление по делу {context.Case.PublicCaseNumber}",
            "По делу получено судебное уведомление. Автоматическое восстановление приостановлено.",
            $"court-action:{context.Case.Id}:{context.UtcNow.Ticks}", context.UtcNow, ct);
        Audit(context, "copyright.courtAction.reported");
        return CopyrightCommandOutcome.Ok();
    }

    public async Task<CopyrightCommandOutcome> ClearCourtActionAsync(CopyrightCommandContext context, ClearCourtActionCommandRequest request, CancellationToken ct)
    {
        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length == 0) return CopyrightCommandOutcome.Error(400, "reason_required", "Причина снятия судебного уведомления обязательна.");
        var actions = await db.Set<CourtAction>().Where(x => x.CaseId == context.Case.Id && x.ResolvedAt == null).ToListAsync(ct);
        foreach (var action in actions)
        {
            action.ResolvedAt = context.UtcNow;
            action.ResolvedReason = reason;
        }
        context.Case.LastDecisionByUserId = context.StaffUserId;
        AddEvent(context, "courtActionCleared", "Судебное уведомление закрыто", Mask(reason));
        await notifications.NotifyPartiesAsync(context.Case, $"Судебное уведомление по делу {context.Case.PublicCaseNumber}",
            $"Судебное уведомление закрыто: {reason}", $"court-cleared:{context.Case.Id}:{context.UtcNow.Ticks}", context.UtcNow, ct);
        Audit(context, "copyright.courtAction.cleared");
        return CopyrightCommandOutcome.Ok();
    }

    public async Task<CopyrightCommandOutcome> ConfirmInfringementAsync(CopyrightCommandContext context, ConfirmInfringementCommandRequest request, CancellationToken ct)
    {
        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length < 5) return CopyrightCommandOutcome.Error(400, "reason_required", "Основание должно содержать не менее 5 символов.");
        Guid targetUserId;
        if (!string.IsNullOrWhiteSpace(request.UserId))
        {
            if (!Guid.TryParse(request.UserId, out targetUserId) ||
                !await db.Set<ApplicationUser>().AnyAsync(x => x.Id == targetUserId, ct))
                return CopyrightCommandOutcome.Error(400, "invalid_target_user", "Пользователь для подтверждения нарушения не найден.");
        }
        else
        {
            var target = await db.Set<CaseTarget>().AsNoTracking().Where(x => x.CaseId == context.Case.Id)
                .OrderBy(x => x.CreatedAt).FirstOrDefaultAsync(ct);
            if (target is null) return CopyrightCommandOutcome.Error(400, "target_owner_not_found", "Владелец цели не найден.");
            var owner = await db.Set<CaseTarget>().AsNoTracking().Where(x => x.Id == target.Id)
                .Join(db.Set<Memorial.Api.Modules.Catalog.Domain.Work>().AsNoTracking(), x => x.WorkId, work => work.Id, (_, work) => work)
                .Select(work => work.OwnerUserId ?? work.Author.UserId).FirstOrDefaultAsync(ct);
            if (owner is null) return CopyrightCommandOutcome.Error(400, "target_owner_not_found", "Владелец цели не найден.");
            targetUserId = owner.Value;
        }

        var active = await db.Set<ConfirmedInfringementRecord>().AnyAsync(
            x => x.CaseId == context.Case.Id && x.UserId == targetUserId && x.ReversedAt == null, ct);
        if (!active)
        {
            var record = new ConfirmedInfringementRecord
            {
                Id = Guid.NewGuid(),
                CaseId = context.Case.Id,
                UserId = targetUserId,
                Reason = reason,
                ConfirmedAt = context.UtcNow,
                ConfirmedBy = context.StaffUserId
            };
            db.Add(record);
            db.Add(new UserReputationLedgerEntry
            {
                Id = Guid.NewGuid(),
                UserId = targetUserId,
                SourceKind = "copyright",
                SourceRecordId = record.Id,
                Delta = 1,
                Reversed = false,
                Reason = reason,
                CreatedAt = context.UtcNow
            });
        }
        context.Case.LastDecisionByUserId = context.StaffUserId;
        AddEvent(context, "infringementConfirmed", "Нарушение подтверждено решением специалиста", Mask(reason));
        Audit(context, "copyright.infringement.confirmed");
        return CopyrightCommandOutcome.Ok();
    }

    public Task<CopyrightCommandOutcome> ClaimantAbuseFlagAsync(CopyrightCommandContext context, ClaimantAbuseFlagCommandRequest request, CancellationToken ct)
    {
        var reason = request.Reason?.Trim() ?? string.Empty;
        if (request.Flag && reason.Length == 0)
            return Task.FromResult(CopyrightCommandOutcome.Error(400, "reason_required", "Причина отметки обязательна."));
        context.Case.AbuseFlag = request.Flag;
        context.Case.AbuseFlagReason = request.Flag ? reason : null;
        context.Case.LastDecisionByUserId = context.StaffUserId;
        AddEvent(context, "claimantReviewFlagUpdated", "Дополнительная проверка заявителя обновлена", reason);
        Audit(context, "copyright.claimantAbuse.updated");
        return Task.FromResult(CopyrightCommandOutcome.Ok());
    }

    public async Task<CopyrightCommandOutcome> ResolveAppealAsync(CopyrightCommandContext context, Guid appealId, ResolveAppealCommandRequest request, CancellationToken ct)
    {
        var appeal = await db.Set<CaseAppeal>().SingleOrDefaultAsync(x => x.Id == appealId && x.CaseId == context.Case.Id, ct);
        if (appeal is null) return CopyrightCommandOutcome.Error(404, "appeal_not_found", "Апелляция не найдена.");
        if (appeal.Status != "pending") return CopyrightCommandOutcome.Error(409, "appeal_already_reviewed", "Апелляция уже рассмотрена.");
        if (appeal.OriginalReviewerId == context.StaffUserId)
            return CopyrightCommandOutcome.Error(409, "different_reviewer_required", "Апелляцию должен рассмотреть другой специалист.");
        var decision = request.Decision?.Trim();
        var note = request.Note?.Trim() ?? string.Empty;
        if (decision is not ("accepted" or "rejected"))
            return CopyrightCommandOutcome.Error(400, "invalid_appeal_decision", "Решение должно быть accepted или rejected.");
        if (note.Length == 0) return CopyrightCommandOutcome.Error(400, "note_required", "Пояснение решения обязательно.");
        appeal.Status = decision;
        appeal.ReviewedByUserId = context.StaffUserId;
        appeal.ReviewedAt = context.UtcNow;
        appeal.ResolutionNote = note;
        context.Case.LastDecisionByUserId = context.StaffUserId;
        var targets = await db.Set<CaseTarget>().Where(x => x.CaseId == context.Case.Id).ToListAsync(ct);
        if (decision == "accepted")
        {
            foreach (var target in targets)
            {
                target.Action = CaseTargetAction.Reinstated;
                if (target.LinkedMoratoriumId is not null)
                    await moratoriums.LiftCoreAsync(db, target.LinkedMoratoriumId.Value, note,
                        context.StaffUserId, "legalReviewer", context.UtcNow, ct);
            }
            var holds = await db.Set<LegalHold>().Where(x => x.CaseId == context.Case.Id && x.LiftedAt == null).ToListAsync(ct);
            foreach (var hold in holds)
            {
                hold.LiftedAt = context.UtcNow;
                hold.LiftedBy = context.StaffUserId;
                hold.LiftReason = note;
            }
            var confirmed = await db.Set<ConfirmedInfringementRecord>()
                .Where(x => x.CaseId == context.Case.Id && x.ReversedAt == null).ToListAsync(ct);
            var confirmedIds = confirmed.Select(x => x.Id).ToArray();
            foreach (var record in confirmed)
            {
                record.ReversedAt = context.UtcNow;
                record.ReversedBy = context.StaffUserId;
            }
            var ledger = await db.Set<UserReputationLedgerEntry>().Where(x => x.SourceKind == "copyright" &&
                confirmedIds.Contains(x.SourceRecordId) && !x.Reversed).ToListAsync(ct);
            foreach (var entry in ledger) entry.Reversed = true;
            context.Case.Resolution = CaseResolution.Reinstated;
            context.Case.CaseStatus = CaseStatus.Closed;
            context.Case.TargetAction = CaseTargetAction.Reinstated;
            AddEvent(context, "appealAccepted", $"Апелляция удовлетворена: {Mask(note)}", note);
            await notifications.NotifyPartiesAsync(context.Case, $"Апелляция по делу {context.Case.PublicCaseNumber}",
                $"Апелляция удовлетворена: {note}", $"appeal-accepted:{appeal.Id}", context.UtcNow, ct);
            await ReindexAsync(targets, context.UtcNow, ct);
        }
        else
        {
            AddEvent(context, "appealRejected", $"Апелляция отклонена: {Mask(note)}", note);
            await notifications.NotifyPartiesAsync(context.Case, $"Апелляция по делу {context.Case.PublicCaseNumber}",
                $"Апелляция отклонена: {note}", $"appeal-rejected:{appeal.Id}", context.UtcNow, ct);
        }
        Audit(context, $"copyright.appeal.{decision}");
        return CopyrightCommandOutcome.Ok();
    }

    private void ApplyCourtAction(CopyrightCommandContext context, string reference, string? notes)
    {
        db.Add(new CourtAction
        {
            Id = Guid.NewGuid(),
            CaseId = context.Case.Id,
            Reference = reference,
            Notes = notes,
            ReportedAt = context.UtcNow,
            ReportedBy = context.StaffUserId
        });
        var counterNotices = db.Set<CounterNotice>().Local.Where(x => x.CaseId == context.Case.Id).ToList();
        foreach (var counterNotice in counterNotices.Where(x => x.Status is CounterNoticeStatus.Submitted or
                     CounterNoticeStatus.NeedsInformation or CounterNoticeStatus.Forwarded or CounterNoticeStatus.ReinstatementScheduled))
            counterNotice.Status = CounterNoticeStatus.CourtActionReported;
        var pendingQuery = db.Set<CounterNotice>().Where(x => x.CaseId == context.Case.Id &&
            (x.Status == CounterNoticeStatus.Submitted || x.Status == CounterNoticeStatus.NeedsInformation ||
             x.Status == CounterNoticeStatus.Forwarded || x.Status == CounterNoticeStatus.ReinstatementScheduled));
        foreach (var counterNotice in pendingQuery.AsEnumerable()) counterNotice.Status = CounterNoticeStatus.CourtActionReported;
    }

    private CaseEvent AddEvent(CopyrightCommandContext context, string type, string publicSummary, string? internalDetail)
    {
        var item = new CaseEvent
        {
            Id = Guid.NewGuid(),
            CaseId = context.Case.Id,
            EventType = type,
            PublicSummary = publicSummary,
            InternalDetail = internalDetail,
            ActorUserId = context.StaffUserId,
            CreatedAt = context.UtcNow
        };
        db.Add(item);
        return item;
    }

    private void Audit(CopyrightCommandContext context, string action) =>
        AuditEventWriter.Add(db, context.StaffUserId, "legalReviewer", action, "copyright_case", context.Case.Id,
            null, context.UtcNow);

    private async Task ReindexAsync(IEnumerable<CaseTarget> targets, DateTimeOffset now, CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        foreach (var workId in targets.Select(x => x.WorkId).Distinct())
            await indexRebuilder.RebuildWorkIndexAsync(workId, now, ct);
    }

    private void RecalculateTargetAction(CopyrightCase item)
    {
        var actions = db.Set<CaseTarget>().Local.Where(x => x.CaseId == item.Id).Select(x => x.Action).ToList();
        item.TargetAction = actions.Any(x => x == CaseTargetAction.Disabled) ? CaseTargetAction.Disabled :
            actions.Any(x => x == CaseTargetAction.TemporarilyDisabled) ? CaseTargetAction.TemporarilyDisabled :
            actions.Any(x => x == CaseTargetAction.Reinstated) ? CaseTargetAction.Reinstated : CaseTargetAction.None;
    }

    private static bool IsBlocking(CaseTarget target) =>
        target.Action is CaseTargetAction.TemporarilyDisabled or CaseTargetAction.Disabled;

    private static string Mask(string value) =>
        Regex.Replace(value, "[A-Za-z0-9._%+\\-]+@[A-Za-z0-9.\\-]+\\.[A-Za-z]{2,}", "[email скрыт]");
}
