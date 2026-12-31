using System.Security.Claims;
using System.Text.RegularExpressions;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Identity.Domain;
using Memorial.Api.Modules.Media.Application;
using Memorial.Api.Modules.Moderation.Application.Copyright;
using Memorial.Api.Modules.Moderation.Domain.Copyright;
using Memorial.Api.Shared.Api;
using Memorial.Api.Shared.Cryptography;
using Memorial.Api.Shared.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Moderation.Api;

[ApiController]
[Route("api/v1/copyright")]
[Authorize(Policy = AuthorizationPolicies.LegalReviewerOnly)]
public sealed class CopyrightStaffController(
    MemorialDbContext db,
    CopyrightProjection projection,
    CopyrightCommandExecutor commands,
    CopyrightStaffOperations operations,
    CopyrightAccessService access,
    CopyrightNotificationService notifications,
    IFieldEncryptionService encryption,
    IObjectStorage objectStorage,
    IConfiguration configuration) : ControllerBase
{
    [HttpGet("cases")]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        CaseStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<CaseStatus>(status, true, out var parsed))
                return ApiProblem.Create(400, "invalid_case_status", "Неизвестный статус дела.");
            parsedStatus = parsed;
        }
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var query = db.Set<CopyrightCase>().AsNoTracking();
        if (parsedStatus is not null) query = query.Where(x => x.CaseStatus == parsedStatus);
        var total = await query.CountAsync(ct);
        var urgentIds = await db.Set<CourtAction>().AsNoTracking().Where(x => x.ResolvedAt == null)
            .Select(x => x.CaseId).Distinct().ToListAsync(ct);
        var cases = await query.OrderByDescending(x => urgentIds.Contains(x.Id)).ThenBy(x => x.CreatedAt).ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var items = new List<CopyrightCaseSummaryDto>();
        foreach (var item in cases)
        {
            items.Add(new CopyrightCaseSummaryDto(
                item.Id, item.PublicCaseNumber, item.CaseStatus, item.Resolution, item.TargetAction,
                item.JurisdictionProfile, item.CreatedAt, item.UpdatedAt, item.Version, item.ClaimantPublicName,
                item.EmailConfirmed, item.RequiresEnhancedReview, urgentIds.Contains(item.Id) ? "court-deadline" : "standard",
                await db.Set<CaseTarget>().CountAsync(x => x.CaseId == item.Id, ct),
                await db.Set<CounterNotice>().CountAsync(x => x.CaseId == item.Id, ct),
                await db.Set<CaseAppeal>().CountAsync(x => x.CaseId == item.Id && x.Status == "pending", ct),
                await db.Set<LegalHold>().CountAsync(x => x.CaseId == item.Id && x.LiftedAt == null, ct)));
        }
        return Ok(new CopyrightCaseListDto(items, total, page, pageSize));
    }

    [HttpGet("cases/by-number/{caseNumber}")]
    public async Task<IActionResult> ByNumber(string caseNumber, CancellationToken ct)
    {
        var id = await db.Set<CopyrightCase>().AsNoTracking()
            .Where(x => x.PublicCaseNumber.ToLower() == caseNumber.Trim().ToLower()).Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
        if (id is null) return ApiProblem.Create(404, "case_not_found", "Дело не найдено.");
        return Ok(await projection.StaffAsync(id.Value, ct));
    }

    [HttpGet("cases/{caseId:guid}")]
    public async Task<IActionResult> Get(Guid caseId, CancellationToken ct)
    {
        var item = await projection.StaffAsync(caseId, ct);
        return item is null ? ApiProblem.Create(404, "case_not_found", "Дело не найдено.") : Ok(item);
    }

    [HttpGet("cases/{caseId:guid}/contacts")]
    public async Task<IActionResult> Contacts(Guid caseId, CancellationToken ct)
    {
        PrivateNoStore();
        if (!await db.Set<CopyrightCase>().AnyAsync(x => x.Id == caseId, ct))
            return ApiProblem.Create(404, "case_not_found", "Дело не найдено.");
        var claimant = await db.Set<CaseParty>().AsNoTracking().SingleAsync(x => x.CaseId == caseId && x.Role == "claimant", ct);
        string? Decrypt(string? value, string field) => value is null ? null :
            encryption.Decrypt(value, CopyrightIntakeService.PartyFieldAad(claimant.Id, field));
        var owners = await notifications.OwnersAsync(caseId, ct);
        AuditEventWriter.Add(db, StaffId(), "legalReviewer", "copyright.contacts.viewed", "copyright_case", caseId);
        await db.SaveChangesAsync(ct);
        return Ok(new
        {
            claimant = new { email = Decrypt(claimant.EncryptedEmail, "email"), phone = Decrypt(claimant.EncryptedPhone, "phone"), address = Decrypt(claimant.EncryptedAddress, "address") },
            authorEmails = owners.Select(x => new { userId = x.UserId, email = x.Email, displayName = x.DisplayName }).ToList()
        });
    }

    [HttpPost("cases/{caseId:guid}/messages")]
    public async Task<IActionResult> StaffMessage(Guid caseId, MessageRequest request, CancellationToken ct)
    {
        PrivateNoStore();
        var item = await db.Set<CopyrightCase>().SingleOrDefaultAsync(x => x.Id == caseId, ct);
        if (item is null) return ApiProblem.Create(404, "case_not_found", "Дело не найдено.");
        var body = request.Body?.Trim() ?? string.Empty;
        if (body.Length is < 1 or > 4000) return ApiProblem.Create(400, "invalid_message", "Сообщение должно содержать от 1 до 4000 символов.");
        var now = DateTimeOffset.UtcNow;
        var message = new CaseMessage
        {
            Id = Guid.NewGuid(),
            CaseId = caseId,
            Side = "staff",
            AuthorLabel = "Специалист по правам",
            Body = body,
            AuthorUserId = StaffId(),
            CreatedAt = now
        };
        db.Add(message);
        item.UpdatedAt = now;
        await notifications.NotifyClaimantAsync(caseId, $"Новое сообщение по делу {item.PublicCaseNumber}",
            $"В деле {item.PublicCaseNumber} новое сообщение от специалиста. Откройте страницу дела, чтобы прочитать его.",
            $"case-msg:{message.Id}", now, ct);
        await db.SaveChangesAsync(ct);
        return Ok(new CaseMessageItemDto(message.Id, message.Side, message.AuthorLabel, message.Body, message.CreatedAt));
    }

    [HttpPost("cases/{caseId:guid}/workflow")]
    public Task<IActionResult> Workflow(Guid caseId, WorkflowCommandRequest request, CancellationToken ct) =>
        commands.ExecuteAsync(caseId, "workflow", request, request.ExpectedVersion, Key(), StaffId(),
            (context, token) => operations.WorkflowAsync(context, request, token), ct);

    [HttpPost("cases/{caseId:guid}/restriction")]
    public Task<IActionResult> Restriction(Guid caseId, RestrictionCommandRequest request, CancellationToken ct) =>
        commands.ExecuteAsync(caseId, "restriction", request, request.ExpectedVersion, Key(), StaffId(),
            (context, token) => operations.RestrictionAsync(context, request, token), ct);

    [HttpPost("cases/{caseId:guid}/counter-notice/review")]
    public Task<IActionResult> CounterNoticeReview(Guid caseId, CounterNoticeReviewCommandRequest request, CancellationToken ct) =>
        commands.ExecuteAsync(caseId, "counterNotice.review", request, request.ExpectedVersion, Key(), StaffId(),
            (context, token) => operations.CounterNoticeReviewAsync(context, request, token), ct);

    [HttpPost("cases/{caseId:guid}/court-action")]
    public Task<IActionResult> CourtAction(Guid caseId, CourtActionCommandRequest request, CancellationToken ct) =>
        commands.ExecuteAsync(caseId, "courtAction", request, request.ExpectedVersion, Key(), StaffId(),
            (context, token) => operations.CourtActionAsync(context, request, token), ct);

    [HttpPost("cases/{caseId:guid}/court-action/clear")]
    public Task<IActionResult> ClearCourtAction(Guid caseId, ClearCourtActionCommandRequest request, CancellationToken ct) =>
        commands.ExecuteAsync(caseId, "courtAction.clear", request, request.ExpectedVersion, Key(), StaffId(),
            (context, token) => operations.ClearCourtActionAsync(context, request, token), ct);

    [HttpPost("cases/{caseId:guid}/confirm-infringement")]
    public Task<IActionResult> ConfirmInfringement(Guid caseId, ConfirmInfringementCommandRequest request, CancellationToken ct) =>
        commands.ExecuteAsync(caseId, "confirmInfringement", request, request.ExpectedVersion, Key(), StaffId(),
            (context, token) => operations.ConfirmInfringementAsync(context, request, token), ct);

    [HttpPost("cases/{caseId:guid}/claimant-abuse-flag")]
    public Task<IActionResult> ClaimantAbuseFlag(Guid caseId, ClaimantAbuseFlagCommandRequest request, CancellationToken ct) =>
        commands.ExecuteAsync(caseId, "claimantAbuseFlag", request, request.ExpectedVersion, Key(), StaffId(),
            (context, token) => operations.ClaimantAbuseFlagAsync(context, request, token), ct);

    [HttpGet("appeals")]
    public async Task<IActionResult> Appeals([FromQuery] string? status, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(status) && status is not ("pending" or "accepted" or "rejected"))
            return ApiProblem.Create(400, "invalid_appeal_status", "Неизвестный статус апелляции.");
        var query = db.Set<CaseAppeal>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(x => x.Status == status);
        var items = await query.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToListAsync(ct);
        var caseIds = items.Select(x => x.CaseId).Distinct().ToArray();
        var numbers = await db.Set<CopyrightCase>().AsNoTracking().Where(x => caseIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.PublicCaseNumber, ct);
        return Ok(items.Select(x => CopyrightProjection.MapAppeal(x, numbers[x.CaseId])).ToList());
    }

    [HttpPost("appeals/{appealId:guid}/resolve")]
    public async Task<IActionResult> ResolveAppeal(Guid appealId, ResolveAppealCommandRequest request, CancellationToken ct)
    {
        var caseId = await db.Set<CaseAppeal>().AsNoTracking().Where(x => x.Id == appealId)
            .Select(x => (Guid?)x.CaseId).SingleOrDefaultAsync(ct);
        if (caseId is null) return ApiProblem.Create(404, "appeal_not_found", "Апелляция не найдена.");
        return await commands.ExecuteAsync(caseId.Value, "appeal.resolve", request, request.ExpectedVersion, Key(), StaffId(),
            (context, token) => operations.ResolveAppealAsync(context, appealId, request, token), ct);
    }

    [HttpGet("users/{userId:guid}/repeat-assessment")]
    public async Task<IActionResult> RepeatAssessment(Guid userId, CancellationToken ct)
    {
        var count = await db.Set<ConfirmedInfringementRecord>().AsNoTracking()
            .CountAsync(x => x.UserId == userId && x.ReversedAt == null, ct);
        var step = count switch { 0 => "none", 1 => "warning", 2 => "premoderation", 3 or 4 => "temporaryRestrictionReview", _ => "humanTerminationReview" };
        return Ok(new RepeatAssessmentDto(userId, count, step, true, false));
    }

    [HttpGet("case-targets/{caseTargetId:guid}/snapshot")]
    public async Task<IActionResult> Snapshot(Guid caseTargetId, CancellationToken ct)
    {
        PrivateNoStore();
        var target = await db.Set<CaseTarget>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == caseTargetId, ct);
        if (target is null) return ApiProblem.Create(404, "target_not_found", "Цель не найдена.");
        AuditEventWriter.Add(db, StaffId(), "legalReviewer", "copyright.snapshot.viewed", "case_target", caseTargetId);
        await db.SaveChangesAsync(ct);
        return Ok(new { contentSnapshot = target.ContentSnapshot });
    }

    [HttpPost("evidence/{evidenceId:guid}/share")]
    public async Task<IActionResult> ShareEvidence(Guid evidenceId, CancellationToken ct)
    {
        PrivateNoStore();
        var item = await db.Set<EvidenceItem>().SingleOrDefaultAsync(x => x.Id == evidenceId, ct);
        if (item is null) return ApiProblem.Create(404, "evidence_not_found", "Доказательство не найдено.");
        if (!item.SharedWithOtherParty)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            item.SharedWithOtherParty = true;
            var now = DateTimeOffset.UtcNow;
            var caseEvent = new CaseEvent
            {
                Id = Guid.NewGuid(),
                CaseId = item.CaseId,
                EventType = "evidenceShared",
                PublicSummary = "Доказательство передано другой стороне",
                ActorUserId = StaffId(),
                CreatedAt = now
            };
            db.Add(caseEvent);
            AuditEventWriter.Add(db, StaffId(), "legalReviewer", "copyright.evidence.shared", "evidence", evidenceId, null, now);
            if (item.UploadedBySide == "claimant")
                await notifications.NotifyAuthorAsync(item.CaseId, "Передано доказательство по делу",
                    "Специалист передал доказательство заявителя для просмотра.", $"evidence-shared:{caseEvent.Id}", now, ct);
            else
                await notifications.NotifyClaimantAsync(item.CaseId, "Передано доказательство по делу",
                    "Специалист передал доказательство для просмотра.", $"evidence-shared:{caseEvent.Id}", now, ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        return Ok(CopyrightProjection.MapEvidence(item));
    }

    [AllowAnonymous]
    [HttpGet("evidence/{evidenceId:guid}/download")]
    public async Task<IActionResult> DownloadEvidence(Guid evidenceId, CancellationToken ct)
    {
        PrivateNoStore();
        var item = await db.Set<EvidenceItem>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == evidenceId, ct);
        if (item is null || item.StorageKey is null) return ApiProblem.Create(404, "evidence_not_found", "Доказательство не найдено.");
        var userId = CurrentUserId();
        var isStaff = User.IsInRole(MemorialRoles.LegalReviewer) || User.IsInRole(MemorialRoles.Admin);
        var allowed = isStaff;
        if (!allowed)
        {
            var caseItem = await db.Set<CopyrightCase>().AsNoTracking().SingleAsync(x => x.Id == item.CaseId, ct);
            var resolved = await access.ResolveAsync(caseItem, Request.Headers["X-Case-Access-Token"].FirstOrDefault(),
                userId, false, ct);
            if (resolved.Success)
            {
                allowed = resolved.ViewerRole switch
                {
                    "claimant" => item.UploadedBySide == "claimant" || item.SharedWithOtherParty,
                    "author" => item.UploadedBySide == "author" || item.SharedWithOtherParty,
                    _ => false
                };
            }
            else if (resolved.ErrorStatus == 401) return ApiProblem.Create(401, "evidence_access_required", "Требуется доступ стороны.");
        }
        if (!allowed) return ApiProblem.Create(userId is null && string.IsNullOrWhiteSpace(Request.Headers["X-Case-Access-Token"].FirstOrDefault()) ? 401 : 403,
            "evidence_access_denied", "Нет доступа к этому доказательству.");
        var maxBytes = configuration.GetValue("Copyright:MaxEvidenceBytes", 15 * 1024 * 1024);
        byte[]? bytes;
        try { bytes = await objectStorage.ReadBytesAsync(item.StorageKey, maxBytes, ct); }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return ApiProblem.Create(503, "media_storage_unavailable", "Приватное хранилище доказательств временно недоступно.");
        }
        if (bytes is null || bytes.LongLength > maxBytes) return ApiProblem.Create(404, "evidence_not_found", "Файл доказательства не найден.");
        var safeName = Regex.Replace(Path.GetFileName(item.FileName) ?? "evidence", "[^a-zA-Z0-9._-]", "_");
        Response.Headers.ContentDisposition = $"attachment; filename=\"{safeName}\"";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(bytes, item.ContentType);
    }

    private string? Key() => Request.Headers["Idempotency-Key"].FirstOrDefault();
    private Guid StaffId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private Guid? CurrentUserId() => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    private void PrivateNoStore() => Response.Headers.CacheControl = "private, no-store";
}
