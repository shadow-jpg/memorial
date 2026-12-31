using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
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
[AllowAnonymous]
[Route("api/v1/public/copyright")]
public sealed class PublicCopyrightController(
    MemorialDbContext db,
    CopyrightIntakeService intake,
    CopyrightAccessService access,
    CopyrightProjection projection,
    IFieldEncryptionService encryption,
    IObjectStorage objectStorage,
    IConfiguration configuration) : ControllerBase
{
    [HttpGet("declaration")]
    public ActionResult<CopyrightDeclarationDto> Declaration() => Ok(new CopyrightDeclarationDto(
        CopyrightIntakeService.DeclarationVersion,
        CopyrightIntakeService.DeclarationText,
        CopyrightIntakeService.SharingNotice));

    [HttpPost("cases")]
    public async Task<IActionResult> CreateCase(CreateCopyrightCaseRequest request, CancellationToken ct)
    {
        try
        {
            var result = await intake.CreateAsync(request, Request.Headers["Idempotency-Key"].FirstOrDefault(),
                CurrentUserId(), Request.Host.Host, ct);
            Response.Headers.CacheControl = "no-store";
            return StatusCode(StatusCodes.Status202Accepted, result);
        }
        catch (CopyrightApiException exception)
        {
            return Problem(exception);
        }
    }

    [HttpPost("cases/{caseNumber}/confirm-email")]
    public async Task<IActionResult> ConfirmEmail(string caseNumber, ConfirmEmailRequest request, CancellationToken ct)
    {
        PrivateNoStore();
        var item = await db.Set<CopyrightCase>().SingleOrDefaultAsync(
            x => x.PublicCaseNumber.ToLower() == caseNumber.Trim().ToLower(), ct);
        if (item is null) return ApiProblem.Create(404, "case_not_found", "Дело не найдено.");
        if (item.EmailConfirmed) return Ok(new ConfirmEmailResponse(item.PublicCaseNumber, true));
        var now = DateTimeOffset.UtcNow;
        if (string.IsNullOrWhiteSpace(request.Token) || item.EmailConfirmationExpiresAt <= now ||
            !string.Equals(CopyrightAccessService.HashToken(request.Token.Trim()), item.EmailConfirmationTokenHash, StringComparison.Ordinal))
            return ApiProblem.Create(400, "invalid_confirmation_token", "Ссылка подтверждения недействительна или истекла.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        item.EmailConfirmed = true;
        item.UpdatedAt = now;
        db.Add(new CaseEvent
        {
            Id = Guid.NewGuid(),
            CaseId = item.Id,
            EventType = "claimantEmailConfirmed",
            PublicSummary = "Email заявителя подтверждён",
            CreatedAt = now
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Ok(new ConfirmEmailResponse(item.PublicCaseNumber, true));
    }

    [HttpGet("cases/{caseNumber}/view")]
    public async Task<IActionResult> View(string caseNumber, CancellationToken ct)
    {
        PrivateNoStore();
        var resolved = await ResolveAsync(caseNumber, ct);
        if (!resolved.Success) return AccessError(resolved);
        return Ok(await projection.PartyAsync(resolved.Case!, resolved.ViewerRole!, ct));
    }

    [HttpPost("cases/{caseNumber}/messages")]
    public async Task<IActionResult> AddMessage(string caseNumber, MessageRequest request, CancellationToken ct)
    {
        PrivateNoStore();
        var resolved = await ResolveAsync(caseNumber, ct);
        if (!resolved.Success) return AccessError(resolved);
        var body = request.Body?.Trim() ?? string.Empty;
        if (body.Length is < 1 or > 4000)
            return ApiProblem.Create(400, "invalid_message", "Сообщение должно содержать от 1 до 4000 символов.");
        var role = resolved.ViewerRole!;
        if (role == "staff") role = "staff";
        var message = new CaseMessage
        {
            Id = Guid.NewGuid(),
            CaseId = resolved.Case!.Id,
            Side = role,
            AuthorLabel = role switch { "claimant" => "Заявитель", "author" => "Автор работы", _ => "Специалист по правам" },
            Body = body,
            AuthorUserId = CurrentUserId(),
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.Add(message);
        resolved.Case.UpdatedAt = message.CreatedAt;
        await db.SaveChangesAsync(ct);
        return Ok(new CaseMessageItemDto(message.Id, message.Side, message.AuthorLabel, message.Body, message.CreatedAt));
    }

    [HttpPost("cases/{caseNumber}/counter-notice")]
    public async Task<IActionResult> CounterNotice(string caseNumber, CreateCounterNoticeRequest request, CancellationToken ct)
    {
        PrivateNoStore();
        var item = await db.Set<CopyrightCase>().SingleOrDefaultAsync(
            x => x.PublicCaseNumber.ToLower() == caseNumber.Trim().ToLower(), ct);
        if (item is null) return ApiProblem.Create(404, "case_not_found", "Дело не найдено.");
        var userId = CurrentUserId();
        if (userId is null)
        {
            if (!string.IsNullOrWhiteSpace(AccessToken()))
            {
                var claimant = await access.ResolveAsync(item, AccessToken(), null, false, ct);
                if (claimant.Success) return ApiProblem.Create(403, "author_cookie_required", "Возражение подаётся из аккаунта автора.");
            }
            return ApiProblem.Create(401, "authentication_required", "Войдите в аккаунт автора.");
        }
        if (!await access.IsOwnerAsync(item.Id, userId.Value, ct))
            return ApiProblem.Create(403, "case_access_denied", "Возражение может подать только владелец материала.");
        var text = request.ObjectionText?.Trim() ?? string.Empty;
        if (text.Length is < 20 or > 20000)
            return ApiProblem.Create(400, "invalid_objection_text", "Возражение должно содержать от 20 до 20000 символов.");
        if (request.IncludeDmcaCounterNotice && (!request.DmcaDeclarationsConfirmed ||
            !request.PenaltyOfPerjuryConfirmed || !request.JurisdictionConsentConfirmed ||
            string.IsNullOrWhiteSpace(request.Signature)))
            return ApiProblem.Create(400, "dmca_declarations_required", "Подтвердите все декларации DMCA и укажите подпись.");
        string? contactEmail = null;
        if (request.IncludeDmcaCounterNotice)
        {
            contactEmail = string.IsNullOrWhiteSpace(request.ContactEmail)
                ? await db.Set<ApplicationUser>().Where(x => x.Id == userId).Select(x => x.Email).SingleAsync(ct)
                : request.ContactEmail.Trim();
            if (!IsEmail(contactEmail)) return ApiProblem.Create(400, "invalid_contact_email", "Укажите корректный контактный email.");
        }

        var now = DateTimeOffset.UtcNow;
        var counterNotice = new CounterNotice
        {
            Id = Guid.NewGuid(),
            CaseId = item.Id,
            SubmittedByUserId = userId.Value,
            Status = CounterNoticeStatus.Submitted,
            ObjectionText = text,
            IsDmcaCounterNotice = request.IncludeDmcaCounterNotice,
            DmcaDeclarationsConfirmed = request.DmcaDeclarationsConfirmed,
            PenaltyOfPerjuryConfirmed = request.PenaltyOfPerjuryConfirmed,
            JurisdictionConsentConfirmed = request.JurisdictionConsentConfirmed,
            Signature = request.IncludeDmcaCounterNotice ? request.Signature!.Trim() : null,
            ShareWithClaimant = request.ShareWithClaimant,
            SubmittedAt = now
        };
        if (contactEmail is not null)
            counterNotice.EncryptedContactEmail = encryption.Encrypt(contactEmail, $"counterNotice|{counterNotice.Id}|contact");
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.Add(counterNotice);
        item.CaseStatus = CaseStatus.AwaitingParty;
        item.UpdatedAt = now;
        db.Add(new CaseEvent
        {
            Id = Guid.NewGuid(),
            CaseId = item.Id,
            EventType = "counterNoticeSubmitted",
            PublicSummary = "Автор подал возражение",
            ActorUserId = userId,
            CreatedAt = now
        });
        AuditEventWriter.Add(db, userId, "author", "copyright.counterNotice.submitted", "copyright_case", item.Id, null, now);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Ok(CopyrightProjection.MapCounterNotice(counterNotice, true));
    }

    [HttpPost("cases/{caseNumber}/appeals")]
    public async Task<IActionResult> Appeal(string caseNumber, AppealRequest request, CancellationToken ct)
    {
        PrivateNoStore();
        var resolved = await ResolveAsync(caseNumber, ct);
        if (!resolved.Success) return AccessError(resolved);
        var text = request.Text?.Trim() ?? string.Empty;
        if (text.Length is < 10 or > 5000)
            return ApiProblem.Create(400, "invalid_appeal_text", "Текст апелляции должен содержать от 10 до 5000 символов.");
        var side = resolved.ViewerRole == "author" ? "author" : "claimant";
        var existing = await db.Set<CaseAppeal>().SingleOrDefaultAsync(
            x => x.CaseId == resolved.Case!.Id && x.AppealSide == side && x.Status == "pending", ct);
        if (existing is not null)
            return Ok(new AppealResponse(existing.Id, existing.Status, "Апелляция уже ожидает рассмотрения человеком."));
        var now = DateTimeOffset.UtcNow;
        var appeal = new CaseAppeal
        {
            Id = Guid.NewGuid(),
            CaseId = resolved.Case!.Id,
            AppealSide = side,
            AppellantUserId = CurrentUserId(),
            Text = text,
            Status = "pending",
            OriginalReviewerId = resolved.Case.LastDecisionByUserId,
            CreatedAt = now
        };
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.Add(appeal);
        db.Add(new CaseEvent
        {
            Id = Guid.NewGuid(),
            CaseId = appeal.CaseId,
            EventType = "appealSubmitted",
            PublicSummary = "Получена апелляция для рассмотрения человеком",
            ActorUserId = CurrentUserId(),
            CreatedAt = now
        });
        resolved.Case.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Ok(new AppealResponse(appeal.Id, appeal.Status, "Апелляция передана на рассмотрение человеку."));
    }

    [HttpPost("cases/{caseNumber}/evidence")]
    [RequestSizeLimit(16 * 1024 * 1024)]
    public async Task<IActionResult> UploadEvidence(string caseNumber, IFormFile? file, CancellationToken ct)
    {
        PrivateNoStore();
        var resolved = await ResolveAsync(caseNumber, ct);
        if (!resolved.Success) return AccessError(resolved);
        if (file is null || file.Length == 0) return ApiProblem.Create(400, "evidence_required", "Файл доказательства обязателен.");
        var maxBytes = configuration.GetValue("Copyright:MaxEvidenceBytes", 15 * 1024 * 1024);
        if (file.Length > maxBytes) return ApiProblem.Create(400, "evidence_too_large", "Размер доказательства превышает допустимый.");
        var maxFiles = configuration.GetValue("Copyright:MaxEvidenceFilesPerCase", 30);
        var fileCount = await db.Set<EvidenceItem>().CountAsync(
            x => x.CaseId == resolved.Case!.Id && x.StorageKey != null, ct);
        if (fileCount >= maxFiles) return ApiProblem.Create(400, "evidence_limit_reached", "Достигнут лимит файлов доказательств.");
        await using var source = file.OpenReadStream();
        using var memory = new MemoryStream();
        await source.CopyToAsync(memory, ct);
        var bytes = memory.ToArray();
        if (!EvidenceFileValidator.TryValidate(bytes, file.ContentType, file.FileName, out var contentType))
            return ApiProblem.Create(400, "invalid_evidence_format", "Поддерживаются корректные PNG, JPEG, WebP, PDF и UTF-8 TXT.");
        var id = Guid.NewGuid();
        var key = $"evidence/{resolved.Case!.Id:N}/{id:N}";
        try
        {
            await using var upload = new MemoryStream(bytes, writable: false);
            await objectStorage.UploadStreamAsync(key, upload, contentType, bytes.LongLength, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return ApiProblem.Create(503, "media_storage_unavailable", "Приватное хранилище доказательств временно недоступно.");
        }

        var now = DateTimeOffset.UtcNow;
        var evidence = new EvidenceItem
        {
            Id = id,
            CaseId = resolved.Case.Id,
            FileName = Path.GetFileName(file.FileName),
            ContentType = contentType,
            SizeBytes = bytes.LongLength,
            Sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
            StorageKey = key,
            UploadedBySide = resolved.ViewerRole!,
            UploadedByUserId = CurrentUserId(),
            ScanStatus = "formatChecked",
            CreatedAt = now
        };
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.Add(evidence);
        db.Add(new CaseEvent
        {
            Id = Guid.NewGuid(),
            CaseId = evidence.CaseId,
            EventType = "evidenceAdded",
            PublicSummary = "Добавлено доказательство",
            ActorUserId = CurrentUserId(),
            CreatedAt = now
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return StatusCode(StatusCodes.Status201Created, CopyrightProjection.MapEvidence(evidence));
    }

    private Task<CopyrightAccessResult> ResolveAsync(string caseNumber, CancellationToken ct) =>
        access.ResolveAsync(caseNumber, AccessToken(), CurrentUserId(), IsStaff(), ct);

    private string? AccessToken() => Request.Headers["X-Case-Access-Token"].FirstOrDefault();
    private Guid? CurrentUserId() => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    private bool IsStaff() => User.IsInRole(MemorialRoles.LegalReviewer) || User.IsInRole(MemorialRoles.Admin);

    private IActionResult AccessError(CopyrightAccessResult result) => result.ErrorStatus switch
    {
        404 => ApiProblem.Create(404, "case_not_found", "Дело не найдено."),
        401 => ApiProblem.Create(401, "case_access_required", "Требуется приватная ссылка или вход в аккаунт стороны."),
        _ => ApiProblem.Create(403, "case_access_denied", "Нет доступа к этому делу.")
    };

    private IActionResult Problem(CopyrightApiException exception) =>
        ApiProblem.Create(exception.StatusCode, exception.Code, "Жалоба не принята.", exception.Message);

    private void PrivateNoStore() => Response.Headers.CacheControl = "private, no-store";

    private static bool IsEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        try { return new MailAddress(value.Trim()).Address == value.Trim(); }
        catch (FormatException) { return false; }
    }
}
