using System.Text.RegularExpressions;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Moderation.Domain.Copyright;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Moderation.Application.Copyright;

public sealed partial class CopyrightProjection(MemorialDbContext db)
{
    public async Task<CopyrightCaseStaffDto?> StaffAsync(Guid caseId, CancellationToken ct)
    {
        var item = await db.Set<CopyrightCase>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == caseId, ct);
        if (item is null) return null;
        var claimedWork = await db.Set<ClaimedWork>().AsNoTracking().SingleAsync(x => x.CaseId == caseId, ct);
        var parties = await db.Set<CaseParty>().AsNoTracking().Where(x => x.CaseId == caseId)
            .OrderBy(x => x.Role).ThenBy(x => x.Id).ToListAsync(ct);
        var targets = await db.Set<CaseTarget>().AsNoTracking().Where(x => x.CaseId == caseId)
            .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToListAsync(ct);
        var evidence = await db.Set<EvidenceItem>().AsNoTracking().Where(x => x.CaseId == caseId)
            .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToListAsync(ct);
        var declaration = await db.Set<CaseDeclaration>().AsNoTracking().SingleAsync(x => x.CaseId == caseId, ct);
        var counterNotices = await db.Set<CounterNotice>().AsNoTracking().Where(x => x.CaseId == caseId)
            .OrderByDescending(x => x.SubmittedAt).ThenBy(x => x.Id).ToListAsync(ct);
        var courtActions = await db.Set<CourtAction>().AsNoTracking().Where(x => x.CaseId == caseId)
            .OrderBy(x => x.ReportedAt).ThenBy(x => x.Id).ToListAsync(ct);
        var legalHolds = await db.Set<LegalHold>().AsNoTracking().Where(x => x.CaseId == caseId)
            .OrderByDescending(x => x.StartsAt).ThenBy(x => x.Id).ToListAsync(ct);
        var appeals = await db.Set<CaseAppeal>().AsNoTracking().Where(x => x.CaseId == caseId)
            .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToListAsync(ct);
        var events = await db.Set<CaseEvent>().AsNoTracking().Where(x => x.CaseId == caseId)
            .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToListAsync(ct);
        var messages = await db.Set<CaseMessage>().AsNoTracking().Where(x => x.CaseId == caseId)
            .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToListAsync(ct);

        return new CopyrightCaseStaffDto(
            item.Id, item.PublicCaseNumber, item.CaseStatus, item.Resolution, item.TargetAction, item.Version,
            item.JurisdictionProfile, item.ClaimantPublicName, item.EmailConfirmed, item.RequiresEnhancedReview,
            item.AbuseFlag, item.AbuseFlagReason, item.LastDecisionByUserId, item.AuthorNotifiedAt,
            item.CreatedAt, item.UpdatedAt,
            parties.Select(x => new CasePartyStaffDto(x.Id, x.Role, x.PublicName, x.UserId)).ToList(),
            MapClaimedWork(claimedWork),
            targets.Select(x => new CaseTargetStaffDto(x.Id, x.TargetType, x.WorkId, x.WorkSlugAtFiling,
                x.WorkVersionId, x.WorkPartId, x.BlockId, x.MediaAssetId, x.NormalizedUrl, x.FragmentDescription,
                x.ContentSnapshotHash, x.Action, x.LinkedMoratoriumId, x.CreatedAt)).ToList(),
            evidence.Select(MapEvidence).ToList(),
            [new CaseDeclarationDto(declaration.Id, declaration.Version, declaration.Text, declaration.Signature, declaration.AcceptedAt)],
            counterNotices.Select(x => MapCounterNotice(x, true)).ToList(),
            courtActions.Select(x => new CourtActionDto(x.Id, x.Reference, x.Notes, x.ReportedAt, x.ResolvedAt, x.ResolvedReason)).ToList(),
            legalHolds.Select(MapLegalHold).ToList(),
            appeals.Select(x => MapAppeal(x, item.PublicCaseNumber)).ToList(),
            events.Select(x => new CaseStaffEventDto(x.Id, x.EventType, x.PublicSummary, x.InternalDetail, x.ActorUserId, x.CreatedAt)).ToList(),
            messages.Select(x => MapMessage(x, "staff")).ToList());
    }

    public async Task<CasePartyViewDto> PartyAsync(CopyrightCase item, string viewerRole, CancellationToken ct)
    {
        var claimedWork = await db.Set<ClaimedWork>().AsNoTracking().SingleAsync(x => x.CaseId == item.Id, ct);
        var targets = await db.Set<CaseTarget>().AsNoTracking().Where(x => x.CaseId == item.Id)
            .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToListAsync(ct);
        var evidenceQuery = db.Set<EvidenceItem>().AsNoTracking().Where(x => x.CaseId == item.Id &&
            (viewerRole == "staff" || x.UploadedBySide == viewerRole || x.SharedWithOtherParty));
        var evidence = await evidenceQuery.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToListAsync(ct);
        var messages = await db.Set<CaseMessage>().AsNoTracking().Where(x => x.CaseId == item.Id)
            .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToListAsync(ct);
        var events = await db.Set<CaseEvent>().AsNoTracking().Where(x => x.CaseId == item.Id)
            .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToListAsync(ct);
        var counterNotices = await db.Set<CounterNotice>().AsNoTracking().Where(x => x.CaseId == item.Id)
            .OrderByDescending(x => x.SubmittedAt).ThenBy(x => x.Id).ToListAsync(ct);
        var legalHolds = await db.Set<LegalHold>().AsNoTracking().Where(x => x.CaseId == item.Id)
            .OrderByDescending(x => x.StartsAt).ThenBy(x => x.Id).ToListAsync(ct);

        return new CasePartyViewDto(
            item.PublicCaseNumber, item.CaseStatus, item.Resolution, item.TargetAction, item.Version,
            item.JurisdictionProfile, item.EmailConfirmed, item.ClaimantPublicName, item.RequiresEnhancedReview,
            item.CreatedAt, item.UpdatedAt, viewerRole, MapClaimedWork(claimedWork),
            targets.Select(x => new CaseTargetPartyDto(x.Id, x.TargetType, x.WorkId, x.WorkSlugAtFiling,
                x.WorkVersionId, x.WorkPartId, x.BlockId, x.MediaAssetId, x.NormalizedUrl, x.FragmentDescription,
                x.ContentSnapshotHash, x.Action, x.CreatedAt)).ToList(),
            evidence.Select(MapEvidence).ToList(), messages.Select(x => MapMessage(x, viewerRole)).ToList(),
            events.Select(x => new CasePartyEventDto(x.Id, x.EventType, x.PublicSummary, x.CreatedAt)).ToList(),
            counterNotices.Select(x => MapCounterNotice(x, viewerRole != "claimant" || x.ForwardedAt != null)).ToList(),
            legalHolds.Select(MapLegalHold).ToList());
    }

    public static EvidenceItemDto MapEvidence(EvidenceItem item) => new(
        item.Id, item.FileName, item.ContentType, item.SizeBytes, item.Sha256, item.ExternalUrl,
        item.UploadedBySide, item.CreatedAt, item.ScanStatus, item.SharedWithOtherParty);

    public static CounterNoticeDto MapCounterNotice(CounterNotice item, bool includeText) => new(
        item.Id, item.Status, item.SubmittedAt, item.ForwardedAt, item.EarliestReinstatementDate,
        item.LatestReinstatementDate, includeText ? item.ObjectionText : null);

    public static LegalHoldDto MapLegalHold(LegalHold item) => new(
        item.Id, item.TargetType, item.TargetId, item.Basis, item.Territory, item.ReviewBy,
        item.StartsAt, item.LiftedAt, item.LiftReason);

    public static CaseAppealStaffDto MapAppeal(CaseAppeal item, string caseNumber) => new(
        item.Id, item.CaseId, caseNumber, item.AppealSide, item.Text, item.Status, item.CreatedAt,
        item.OriginalReviewerId, item.ReviewedByUserId, item.ReviewedAt, item.ResolutionNote);

    private static ClaimedWorkDto MapClaimedWork(ClaimedWork item) => new(
        item.Title, item.Author, item.FirstPublicationSource, item.RightsBasis, item.RegistrationInfo, item.LicenseInfo);

    private static CaseMessageItemDto MapMessage(CaseMessage item, string viewerRole) => new(
        item.Id, item.Side, item.AuthorLabel,
        viewerRole != "staff" && item.Side != viewerRole ? EmailPattern().Replace(item.Body, "[email скрыт]") : item.Body,
        item.CreatedAt);

    [GeneratedRegex("[A-Za-z0-9._%+\\-]+@[A-Za-z0-9.\\-]+\\.[A-Za-z]{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex EmailPattern();
}
