using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Application;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Identity.Domain;
using Memorial.Api.Modules.Media.Domain;
using Memorial.Api.Modules.Moderation.Domain.Copyright;
using Memorial.Api.Shared.Cryptography;
using Memorial.Api.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Memorial.Api.Modules.Moderation.Application.Copyright;

public sealed class CopyrightApiException(int statusCode, string code, string detail) : Exception(detail)
{
    public int StatusCode { get; } = statusCode;
    public string Code { get; } = code;
}

public sealed class CopyrightIntakeService(
    MemorialDbContext db,
    IFieldEncryptionService encryption,
    ILookupHashService lookupHash,
    INotificationOutboxWriter outbox,
    IOptions<PublicSiteOptions> siteOptions)
{
    public const string DeclarationVersion = "1.0";
    public const string DeclarationText =
        "Заявитель подтверждает добросовестность сведений, наличие права действовать от своего имени или имени правообладателя и достоверность основания жалобы. Подтверждение не заменяет проверку материалов специалистом.";
    public const string SharingNotice =
        "Другой стороне передаются публичное имя, основание жалобы, сведения об оригинале и отдельные доказательства после передачи специалистом. Email, телефон и адрес не раскрываются другой стороне.";

    public async Task<CopyrightCaseAcceptedDto> CreateAsync(
        CreateCopyrightCaseRequest request,
        string? idempotencyKey,
        Guid? claimantUserId,
        string requestHost,
        CancellationToken ct)
    {
        idempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();
        if (idempotencyKey is { Length: > 200 })
            throw new CopyrightApiException(400, "idempotency_key_required", "Idempotency-Key слишком длинный.");
        if (idempotencyKey is not null)
        {
            var duplicate = await db.Set<CopyrightCase>().AsNoTracking()
                .SingleOrDefaultAsync(x => x.IdempotencyKey == idempotencyKey, ct);
            if (duplicate is not null) return Accepted(duplicate.PublicCaseNumber);
        }

        Validate(request);
        var now = DateTimeOffset.UtcNow;
        var email = request.ClaimantEmail!.Trim();
        var emailHash = lookupHash.ComputeEmailHash(email);
        var previousAbuseCount = await db.Set<CopyrightCase>().AsNoTracking()
            .CountAsync(x => x.ClaimantEmailHash == emailHash && x.AbuseFlag, ct);
        var enhancedReview = previousAbuseCount >= 2;
        var spamSignal = !string.IsNullOrWhiteSpace(request.Website);
        var jurisdiction = string.IsNullOrWhiteSpace(request.JurisdictionProfile)
            ? "general"
            : request.JurisdictionProfile.Trim().ToLowerInvariant();
        var targets = new List<CaseTarget>();
        for (var index = 0; index < request.Targets.Count; index++)
        {
            targets.Add(await BuildTargetAsync(request.Targets[index], requestHost, now, index, ct));
        }

        var id = Guid.NewGuid();
        var caseNumber = await NewCaseNumberAsync(ct);
        var accessToken = NewToken();
        var confirmationToken = NewToken();
        var item = new CopyrightCase
        {
            Id = id,
            PublicCaseNumber = caseNumber,
            CaseStatus = spamSignal || enhancedReview ? CaseStatus.VerificationPending : CaseStatus.Received,
            Resolution = CaseResolution.None,
            TargetAction = CaseTargetAction.None,
            Version = 1,
            JurisdictionProfile = jurisdiction,
            ClaimantUserId = claimantUserId,
            ClaimantEmailHash = emailHash,
            AccessTokenHash = CopyrightAccessService.HashToken(accessToken),
            EmailConfirmationTokenHash = CopyrightAccessService.HashToken(confirmationToken),
            EmailConfirmationExpiresAt = now.AddHours(48),
            ClaimantPublicName = request.ClaimantPublicName!.Trim(),
            RequiresEnhancedReview = enhancedReview,
            SpamSignal = spamSignal,
            IdempotencyKey = idempotencyKey,
            CreatedAt = now,
            UpdatedAt = now
        };
        var claimantPartyId = Guid.NewGuid();
        var claimantParty = new CaseParty
        {
            Id = claimantPartyId,
            CaseId = id,
            Role = "claimant",
            PublicName = item.ClaimantPublicName,
            UserId = claimantUserId,
            EncryptedEmail = EncryptParty(claimantPartyId, "email", email),
            EncryptedPhone = EncryptOptionalParty(claimantPartyId, "phone", request.ClaimantPhone),
            EncryptedAddress = EncryptOptionalParty(claimantPartyId, "address", request.ClaimantAddress),
            CreatedAt = now
        };
        var authorParties = await BuildAuthorPartiesAsync(id, targets, now, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.Add(item);
        db.Add(claimantParty);
        db.AddRange(authorParties);
        db.Add(new ClaimedWork
        {
            Id = Guid.NewGuid(),
            CaseId = id,
            Title = request.ClaimedWorkTitle!.Trim(),
            Author = TrimToNull(request.ClaimedWorkAuthor),
            FirstPublicationSource = request.FirstPublicationSource!.Trim(),
            RightsBasis = request.RightsBasis!.Trim(),
            RegistrationInfo = TrimToNull(request.RegistrationInfo),
            LicenseInfo = TrimToNull(request.LicenseInfo)
        });
        foreach (var target in targets)
        {
            target.CaseId = id;
            db.Add(target);
        }

        foreach (var reference in request.EvidenceReferences ?? [])
        {
            db.Add(new EvidenceItem
            {
                Id = Guid.NewGuid(),
                CaseId = id,
                ContentType = "application/x-external-reference",
                ExternalUrl = reference.Url!.Trim(),
                Sha256 = TrimToNull(reference.Sha256)?.ToLowerInvariant(),
                UploadedBySide = "claimant",
                UploadedByUserId = claimantUserId,
                ScanStatus = "formatChecked",
                CreatedAt = now
            });
        }

        db.Add(new CaseDeclaration
        {
            Id = Guid.NewGuid(),
            CaseId = id,
            Version = DeclarationVersion,
            Text = DeclarationText,
            Signature = request.DeclarationSignature!.Trim(),
            AcceptedAt = now
        });
        db.Add(new CaseEvent
        {
            Id = Guid.NewGuid(),
            CaseId = id,
            EventType = "caseCreated",
            PublicSummary = "Заявление принято к обработке",
            InternalDetail = spamSignal ? "Сигнал honeypot; требуется проверка" :
                enhancedReview ? "Требуется расширенная проверка по предыдущим отметкам" : null,
            ActorUserId = claimantUserId,
            CreatedAt = now
        });
        AuditEventWriter.Add(db, claimantUserId, claimantUserId is null ? "anonymous" : "user",
            "copyright.case.created", "copyright_case", id, null, now);
        var baseUrl = siteOptions.Value.GetBaseUrl();
        var confirmationLink = $"{baseUrl}/copyright/case/{caseNumber}?confirmToken={Uri.EscapeDataString(confirmationToken)}";
        var accessLink = $"{baseUrl}/copyright/case/{caseNumber}?accessToken={Uri.EscapeDataString(accessToken)}";
        var body = $"Номер дела: {caseNumber}\n\nЗаявление принято к обработке. Статус received не означает признание нарушения.\n" +
                   $"Подтвердите email в течение 48 часов: {confirmationLink}\n" +
                   $"Приватная ссылка доступа к делу: {accessLink}\n" +
                   "Сохраните ссылки. Номер дела и подтверждение направляются сразу после постановки письма в очередь.";
        await outbox.EnqueueAsync(db, email, $"Жалоба на авторские права: дело {caseNumber}", body,
            "copyright-case-received", $"case-received:{id}", now, ct: ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Accepted(caseNumber);
    }

    private async Task<CaseTarget> BuildTargetAsync(
        CreateCaseTargetRequest request,
        string requestHost,
        DateTimeOffset now,
        int index,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Url))
            throw new CopyrightApiException(400, "target_url_not_recognized", "Укажите URL материала Memorial.");
        if ((request.FragmentDescription?.Length ?? 0) > 2000)
            throw new CopyrightApiException(400, "fragment_description_too_long", "Описание фрагмента не должно превышать 2000 символов.");
        var path = ParseMemorialPath(request.Url, requestHost);
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Work? work = null;
        WorkPart? part = null;
        if (segments.Length is 2 or 4 && segments[0] == "works")
        {
            var slug = Uri.UnescapeDataString(segments[1]);
            work = await db.Set<Work>().Include(x => x.Author).SingleOrDefaultAsync(x => x.Slug == slug, ct);
            if (work is null)
            {
                var historyWorkId = await db.Set<WorkSlugHistory>().AsNoTracking()
                    .Where(x => x.OldSlug == slug).Select(x => (Guid?)x.WorkId).SingleOrDefaultAsync(ct);
                if (historyWorkId is not null)
                    work = await db.Set<Work>().Include(x => x.Author).SingleOrDefaultAsync(x => x.Id == historyWorkId, ct);
            }

            if (work is not null && segments.Length == 4 && segments[2] == "part")
            {
                var partSlug = Uri.UnescapeDataString(segments[3]);
                part = await db.Set<WorkPart>().SingleOrDefaultAsync(
                    x => x.WorkId == work.Id && x.Slug == partSlug && x.DeletedAt == null, ct);
                if (part is null) throw new CopyrightApiException(404, "target_not_found", "Материал не найден.");
            }
            else if (segments.Length == 4)
            {
                throw new CopyrightApiException(400, "target_url_not_recognized", "URL не является страницей произведения Memorial.");
            }
        }
        else if (segments.Length is 2 or 4 && segments[0] == "read" && Guid.TryParse(segments[1], out var workId))
        {
            work = await db.Set<Work>().Include(x => x.Author).SingleOrDefaultAsync(x => x.Id == workId, ct);
            if (work is not null && segments.Length == 4 && segments[2] == "part" && Guid.TryParse(segments[3], out var partId))
            {
                part = await db.Set<WorkPart>().SingleOrDefaultAsync(
                    x => x.WorkId == work.Id && x.Id == partId && x.DeletedAt == null, ct);
                if (part is null) throw new CopyrightApiException(404, "target_not_found", "Материал не найден.");
            }
            else if (segments.Length == 4)
            {
                throw new CopyrightApiException(400, "target_url_not_recognized", "URL не является страницей чтения Memorial.");
            }
        }
        else
        {
            throw new CopyrightApiException(400, "target_url_not_recognized", "URL не является страницей произведения Memorial.");
        }

        if (work is null || !await PublicVisibility.IsWorkPubliclyVisibleAsync(db, work.Id, now, ct))
            throw new CopyrightApiException(404, "target_not_found", "Материал не найден.");
        if (part is null && request.WorkPartId is not null)
        {
            part = await db.Set<WorkPart>().SingleOrDefaultAsync(
                x => x.Id == request.WorkPartId && x.WorkId == work.Id && x.DeletedAt == null, ct);
            if (part is null) throw new CopyrightApiException(404, "target_not_found", "Часть произведения не найдена.");
        }

        if (part is not null && !await PublicVisibility.IsPartPubliclyVisibleAsync(db, work.Id, part.Id, now, ct))
            throw new CopyrightApiException(404, "target_not_found", "Часть произведения не найдена.");
        var selectedPart = part ?? await db.Set<WorkPart>().AsNoTracking()
            .Where(x => x.WorkId == work.Id && x.DeletedAt == null && x.CurrentPublishedVersionId != null)
            .PubliclyVisibleParts(db, now).OrderBy(x => x.Order).ThenBy(x => x.Id).FirstOrDefaultAsync(ct);
        var versionId = part?.CurrentPublishedVersionId ?? selectedPart?.CurrentPublishedVersionId;
        var version = versionId is null ? null : await db.Set<WorkVersion>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == versionId && !x.IsDraft, ct);
        var blocks = version?.Blocks ?? [];
        ContentBlock? selectedBlock = null;
        if (!string.IsNullOrWhiteSpace(request.BlockId))
        {
            selectedBlock = blocks.SingleOrDefault(x => x.BlockId == request.BlockId);
            if (selectedBlock is null)
                throw new CopyrightApiException(400, "block_not_found", "Указанный блок отсутствует в публичной версии.");
        }

        var mediaAssetId = request.MediaAssetId ?? selectedBlock?.MediaAssetId;
        if (mediaAssetId is not null && !await db.Set<MediaAsset>().AsNoTracking().AnyAsync(x => x.Id == mediaAssetId, ct))
            throw new CopyrightApiException(400, "media_not_found", "Указанный медиаресурс не найден.");
        IEnumerable<ContentBlock> snapshotBlocks = selectedBlock is null ? blocks : new[] { selectedBlock };
        var snapshot = JsonSerializer.Serialize(snapshotBlocks, CopyrightJson.Options);
        var baseUrl = siteOptions.Value.GetBaseUrl();
        var targetType = part is null ? "work" : "part";
        return new CaseTarget
        {
            Id = Guid.NewGuid(),
            TargetType = targetType,
            TargetId = part?.Id ?? work.Id,
            WorkId = work.Id,
            WorkPartId = part?.Id,
            WorkSlugAtFiling = work.Slug,
            WorkVersionId = versionId,
            BlockId = TrimToNull(request.BlockId),
            MediaAssetId = mediaAssetId,
            NormalizedUrl = $"{baseUrl}/works/{work.Slug}" + (part is null ? string.Empty : $"/part/{part.Slug}"),
            FragmentDescription = TrimToNull(request.FragmentDescription),
            ContentSnapshot = snapshot,
            ContentSnapshotHash = Hash(snapshot),
            VisibilityStateAtFiling = "public",
            Action = CaseTargetAction.None,
            CreatedAt = now.AddTicks(index)
        };
    }

    private string ParseMemorialPath(string url, string requestHost)
    {
        url = url.Trim();
        if (url.StartsWith('/') && !url.StartsWith("//", StringComparison.Ordinal)) return url.Split('?', '#')[0];
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new CopyrightApiException(400, "target_url_not_recognized", "Некорректный URL цели.");
        var configuredHost = new Uri(siteOptions.Value.GetBaseUrl()).Host;
        if (!uri.Host.Equals(configuredHost, StringComparison.OrdinalIgnoreCase) &&
            !uri.Host.Equals(requestHost, StringComparison.OrdinalIgnoreCase))
            throw new CopyrightApiException(400, "target_url_not_memorial", "Цель должна находиться на сайте Memorial.");
        return uri.AbsolutePath;
    }

    private async Task<List<CaseParty>> BuildAuthorPartiesAsync(
        Guid caseId, List<CaseTarget> targets, DateTimeOffset now, CancellationToken ct)
    {
        var workIds = targets.Select(x => x.WorkId).Distinct().ToArray();
        var works = await db.Set<Work>().Include(x => x.Author).Where(x => workIds.Contains(x.Id)).ToListAsync(ct);
        var owners = works.Select(x => new { Work = x, UserId = x.OwnerUserId ?? x.Author.UserId })
            .Where(x => x.UserId is not null).GroupBy(x => x.UserId!.Value).Select(x => x.First()).ToList();
        var result = new List<CaseParty>();
        foreach (var owner in owners)
        {
            var user = await db.Set<ApplicationUser>().AsNoTracking().SingleAsync(x => x.Id == owner.UserId, ct);
            var partyId = Guid.NewGuid();
            result.Add(new CaseParty
            {
                Id = partyId,
                CaseId = caseId,
                Role = "author",
                PublicName = owner.Work.Author.DisplayName,
                UserId = owner.UserId,
                EncryptedEmail = EncryptParty(partyId, "email", user.Email ?? string.Empty),
                CreatedAt = now
            });
        }

        return result;
    }

    private string EncryptParty(Guid partyId, string field, string value) =>
        encryption.Encrypt(value, PartyFieldAad(partyId, field));

    private string? EncryptOptionalParty(Guid partyId, string field, string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : EncryptParty(partyId, field, value.Trim());

    public static string PartyFieldAad(Guid partyId, string field) => $"caseparty|{partyId}|{field}";
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    private static string NewToken() => Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
    private static string Base64UrlEncode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static string? TrimToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private async Task<string> NewCaseNumberAsync(CancellationToken ct)
    {
        while (true)
        {
            var value = "CR-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(10)).ToLowerInvariant();
            if (!await db.Set<CopyrightCase>().AnyAsync(x => x.PublicCaseNumber == value, ct)) return value;
        }
    }

    private static CopyrightCaseAcceptedDto Accepted(string caseNumber) => new(
        caseNumber, "received",
        "Заявление принято к обработке. Подтвердите email и сохраните ссылки из письма — ссылка доступа приходит только по email.",
        true);

    private static void Validate(CreateCopyrightCaseRequest request)
    {
        if (request.ClaimantPublicName?.Trim().Length is not (>= 2 and <= 150))
            throw new CopyrightApiException(400, "invalid_claimant_name", "Публичное имя должно содержать от 2 до 150 символов.");
        if (!IsEmail(request.ClaimantEmail))
            throw new CopyrightApiException(400, "invalid_claimant_email", "Укажите корректный email.");
        if (request.ClaimedWorkTitle?.Trim().Length is not (>= 1 and <= 300) ||
            request.FirstPublicationSource?.Trim().Length is not (>= 1 and <= 500) ||
            request.RightsBasis?.Trim().Length is not (>= 1 and <= 2000))
            throw new CopyrightApiException(400, "claimed_work_required", "Заполните сведения об оригинале и основании прав.");
        if (request.Targets.Count is < 1 or > 20)
            throw new CopyrightApiException(400, "targets_required", "Укажите от 1 до 20 целей жалобы.");
        if (request.DeclarationVersion != DeclarationVersion)
            throw new CopyrightApiException(400, "declaration_version_mismatch", "Версия декларации устарела.");
        if ((request.DeclarationSignature?.Trim().Length ?? 0) < 2 || request.DeclarationSignature!.Trim().Length > 300 || !request.GoodFaithConfirmed ||
            !request.AuthorityConfirmed || !request.SharingSummaryConfirmed)
            throw new CopyrightApiException(400, "declarations_required", "Подтвердите декларации и укажите подпись.");
        var jurisdiction = string.IsNullOrWhiteSpace(request.JurisdictionProfile) ? "general" : request.JurisdictionProfile.Trim();
        if (!jurisdiction.Equals("dmca", StringComparison.OrdinalIgnoreCase) &&
            !jurisdiction.Equals("general", StringComparison.OrdinalIgnoreCase))
            throw new CopyrightApiException(400, "invalid_jurisdiction_profile", "Поддерживаются профили dmca и general.");
        foreach (var reference in request.EvidenceReferences ?? [])
        {
            if (!Uri.TryCreate(reference.Url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new CopyrightApiException(400, "invalid_evidence_url", "Доказательственные ссылки должны использовать HTTP или HTTPS.");
            if (reference.Sha256 is not null && (reference.Sha256.Length != 64 ||
                !reference.Sha256.All(Uri.IsHexDigit)))
                throw new CopyrightApiException(400, "invalid_evidence_hash", "SHA-256 должен содержать 64 шестнадцатеричных символа.");
        }
    }

    private static bool IsEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > 320) return false;
        try { return new MailAddress(value.Trim()).Address == value.Trim(); }
        catch (FormatException) { return false; }
    }
}
