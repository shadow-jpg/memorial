using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Application;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Identity.Domain;
using Memorial.Api.Modules.Moderation.Domain;
using Memorial.Api.Modules.Moderation.Domain.Copyright;
using Memorial.Api.Modules.Reading.Application;
using Memorial.Api.Shared.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Memorial.Api.Modules.Moderation.Application.Copyright;

public sealed class CopyrightNotificationService(
    MemorialDbContext db,
    IFieldEncryptionService encryption,
    INotificationWriter notifications,
    INotificationOutboxWriter outbox,
    IOptions<PublicSiteOptions> siteOptions,
    IConfiguration configuration)
{
    public async Task NotifyAuthorRestrictionAsync(
        CopyrightCase item,
        CaseEvent caseEvent,
        string reasonText,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var owners = await OwnersAsync(item.Id, ct);
        var targets = await db.Set<CaseTarget>().AsNoTracking().Where(x => x.CaseId == item.Id)
            .OrderBy(x => x.CreatedAt).ToListAsync(ct);
        var claimed = await db.Set<ClaimedWork>().AsNoTracking().SingleAsync(x => x.CaseId == item.Id, ct);
        var linkedIds = targets.Where(x => x.LinkedMoratoriumId is not null).Select(x => x.LinkedMoratoriumId!.Value).ToArray();
        var moratoriums = await db.Set<Moratorium>().AsNoTracking().Where(x => linkedIds.Contains(x.Id)).ToListAsync(ct);
        var objectText = string.Join("\n", targets.Select(x => $"- {x.WorkSlugAtFiling}: {x.NormalizedUrl}"));
        var duration = moratoriums.Count == 0
            ? item.TargetAction == CaseTargetAction.None
                ? "Ограничение доступа на момент уведомления не установлено."
                : $"Текущее ограничение: {item.TargetAction}."
            : string.Join("; ", moratoriums.Select(x => x.IsIndefinite
                ? "Пока не сниму — без установленного срока"
                : $"до {x.EndsAt:O} UTC")) + $". Статус ограничения дела: {item.TargetAction}.";
        var caseUrl = $"{siteOptions.Value.GetBaseUrl()}/copyright/case/{item.PublicCaseNumber}";
        var support = configuration["PublicSite:SupportContactText"] ??
                      "Команда поддержки Memorial — через страницу дела о правах (раздел сообщений)";
        var body = $"Дело {item.PublicCaseNumber}. {reasonText}\n\nОбъект:\n{objectText}\n\n" +
                   $"Основание жалобы: {claimed.RightsBasis}\nОригинал: {claimed.Title}" +
                   (string.IsNullOrWhiteSpace(claimed.Author) ? string.Empty : $", автор: {claimed.Author}") + "\n\n" +
                   $"Объём и срок ограничения: {duration}\n\n" +
                   "Вы можете подать свободное возражение и доказательства прав через страницу дела. При необходимости приложите лицензию, договор или свидетельство о праве.\n" +
                   "Ограничение и уведомление формируются автоматизированным процессом по решению специалиста; итоговое решение принимает человек, автоматическое удаление или пожизненная блокировка не применяются.\n" +
                   $"Поддержка: {support}\nСтраница возражения и дела: {caseUrl}";
        foreach (var owner in owners)
        {
            await notifications.NotifyUserAsync(db, owner.UserId, "copyright", "Действие по делу об авторских правах",
                $"{item.PublicCaseNumber}: {reasonText}. Откройте страницу дела для возражения.",
                "/studio", targets.FirstOrDefault()?.WorkId, $"copyright:event:{caseEvent.Id}:{owner.UserId}", now, ct);
            if (!string.IsNullOrWhiteSpace(owner.Email))
            {
                await outbox.EnqueueAsync(db, owner.Email, $"Действие по делу {item.PublicCaseNumber}", body,
                    "copyright-author-restriction", $"case-event-notify:{caseEvent.Id}:{owner.UserId}", now, ct: ct);
            }
        }

        if (owners.Count > 0) item.AuthorNotifiedAt = now;
    }

    public async Task NotifyClaimantAsync(
        Guid caseId,
        string subject,
        string body,
        string idempotencyKey,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var party = await db.Set<CaseParty>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CaseId == caseId && x.Role == "claimant", ct);
        if (party is null) return;
        var email = encryption.Decrypt(party.EncryptedEmail, CopyrightIntakeService.PartyFieldAad(party.Id, "email"));
        await outbox.EnqueueAsync(db, email, subject, body, "copyright-party", idempotencyKey, now, ct: ct);
    }

    public async Task NotifyAuthorAsync(
        Guid caseId,
        string subject,
        string body,
        string idempotencyKey,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var owners = await OwnersAsync(caseId, ct);
        foreach (var owner in owners)
        {
            await notifications.NotifyUserAsync(db, owner.UserId, "copyright", subject, body,
                "/studio", null, $"copyright:mail:{idempotencyKey}:{owner.UserId}", now, ct);
            if (!string.IsNullOrWhiteSpace(owner.Email))
                await outbox.EnqueueAsync(db, owner.Email, subject, body, "copyright-party",
                    $"{idempotencyKey}:{owner.UserId}", now, ct: ct);
        }
    }

    public Task NotifyPartiesAsync(
        CopyrightCase item,
        string subject,
        string body,
        string idempotencyKey,
        DateTimeOffset now,
        CancellationToken ct) => NotifyPartiesCoreAsync(item, subject, body, idempotencyKey, now, ct);

    private async Task NotifyPartiesCoreAsync(
        CopyrightCase item, string subject, string body, string idempotencyKey, DateTimeOffset now, CancellationToken ct)
    {
        await NotifyClaimantAsync(item.Id, subject, body, $"{idempotencyKey}:claimant", now, ct);
        await NotifyAuthorAsync(item.Id, subject, body, $"{idempotencyKey}:author", now, ct);
    }

    public async Task<List<AuthorContact>> OwnersAsync(Guid caseId, CancellationToken ct)
    {
        var works = await db.Set<CaseTarget>().AsNoTracking().Where(x => x.CaseId == caseId)
            .Join(db.Set<Work>().AsNoTracking().Include(x => x.Author), target => target.WorkId, work => work.Id,
                (_, work) => work).ToListAsync(ct);
        var userIds = works.Select(x => x.OwnerUserId ?? x.Author.UserId).Where(x => x is not null)
            .Select(x => x!.Value).Distinct().ToArray();
        var users = await db.Set<ApplicationUser>().AsNoTracking().Where(x => userIds.Contains(x.Id)).ToListAsync(ct);
        return users.Select(x => new AuthorContact(x.Id, x.Email, x.DisplayName)).ToList();
    }

    public sealed record AuthorContact(Guid UserId, string? Email, string DisplayName);
}
