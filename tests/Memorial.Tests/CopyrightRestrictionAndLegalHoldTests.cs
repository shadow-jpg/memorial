using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Moderation.Application;
using Memorial.Api.Modules.Moderation.Application.Copyright;
using Memorial.Api.Modules.Moderation.Domain;
using Memorial.Api.Modules.Moderation.Domain.Copyright;
using Memorial.Api.Modules.Publishing.Application;
using Memorial.Api.Modules.Reading.Domain;
using Memorial.Api.Shared.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class CopyrightRestrictionAndLegalHoldTests(MediaApiFactory factory) : IClassFixture<MediaApiFactory>
{
    [Fact]
    public async Task C06_TemporaryMoratoriumDefaults48HoursAndHidesEveryPublicProjection()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C06 видимость моратория");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"c06-{Guid.NewGuid():N}@example.test"));
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        var before = DateTimeOffset.UtcNow;
        var updated = await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction",
            F1bTestHelper.Restriction(1, "temporaryMoratorium"), "c06-moratorium");
        var target = Assert.Single(updated.Targets);
        Assert.NotNull(target.LinkedMoratoriumId);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        var moratorium = await db.Set<Moratorium>().SingleAsync(x => x.Id == target.LinkedMoratoriumId);
        Assert.InRange(moratorium.EndsAt!.Value - before, TimeSpan.FromHours(47.99), TimeSpan.FromHours(48.01));
        Assert.Equal(HttpStatusCode.NotFound, (await setup.Author.Client.GetAsync($"/api/v1/public/works/{setup.Work.Work.Slug}")).StatusCode);
        Assert.DoesNotContain(setup.Work.Work.Slug, await setup.Author.Client.GetStringAsync("/api/v1/public/catalog"));
        Assert.DoesNotContain(setup.Work.Work.Slug, await setup.Author.Client.GetStringAsync($"/api/v1/public/catalog?q={Uri.EscapeDataString(setup.Work.Work.Title)}"));
        Assert.DoesNotContain(setup.Work.Work.Slug, await setup.Author.Client.GetStringAsync("/sitemap.xml"));
        Assert.DoesNotContain(setup.Work.Work.Slug, await setup.Author.Client.GetStringAsync("/rss.xml"));
        Assert.Equal(HttpStatusCode.NotFound, (await setup.Author.Client.GetAsync($"/api/v1/reader/works/{setup.Work.Work.Id}")).StatusCode);
        using var content404 = await setup.Author.Client.GetAsync($"/api/v1/reader/works/{setup.Work.Work.Id}/parts/{setup.Work.Part.Id}/content");
        Assert.Equal(HttpStatusCode.NotFound, content404.StatusCode);
        Assert.DoesNotContain("Текст C06", await content404.Content.ReadAsStringAsync());
        Assert.DoesNotContain("Ограничение для проверки", await (await setup.Author.Client.GetAsync($"/api/v1/public/works/{setup.Work.Work.Slug}")).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task C06_TemporaryDisableSurvivesMoratoriumExpiryAndNotifiesAuthorOnce()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C06 disable expiry");
        var email = $"disable-{Guid.NewGuid():N}@example.test";
        var request = F1bTestHelper.Request(setup.Work, email);
        var accepted = await F1bTestHelper.SubmitAsync(factory, request);
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        var beforeOutbox = await F1bTestHelper.CountOutboxAsync(factory);
        var updated = await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction",
            F1bTestHelper.Restriction(1, "temporaryMoratorium"), "c06-disable");
        Assert.Equal(CaseTargetAction.TemporarilyDisabled, updated.TargetAction);
        Assert.NotNull(updated.AuthorNotifiedAt);
        Assert.True(await F1bTestHelper.CountOutboxAsync(factory) > beforeOutbox);
        using (var scope = factory.Services.CreateScope())
        {
            var expiry = scope.ServiceProvider.GetRequiredService<IMoratoriumExpiryProcessor>();
            await expiry.ProcessExpiredAsync(DateTimeOffset.UtcNow.AddHours(49));
        }
        Assert.Equal(HttpStatusCode.NotFound, (await setup.Author.Client.GetAsync($"/api/v1/public/works/{setup.Work.Work.Slug}")).StatusCode);
        await F1bTestHelper.DeliverAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var letters = scope.ServiceProvider.GetRequiredService<ICapturedEmailStore>().GetEmails(setup.Author.Email);
            var letter = letters.First(x => x.TextBody.Contains(item.CaseNumber));
            Assert.Contains(request.RightsBasis!, letter.TextBody);
            Assert.Contains("автоматизированным процессом", letter.TextBody);
            Assert.Contains("Поддержка", letter.TextBody);
            Assert.DoesNotContain(email, letter.TextBody, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(request.ClaimantPhone!, letter.TextBody);
            Assert.DoesNotContain(request.ClaimantAddress!, letter.TextBody);
        }
        using var notifications = await setup.Author.Client.GetAsync("/api/v1/library/notifications");
        var json = await notifications.Content.ReadFromJsonAsync<JsonElement>(TestJson.Options);
        Assert.Equal(1, json.GetProperty("items").EnumerateArray().Count(x => x.GetProperty("type").GetString() == "copyright"));
    }

    [Fact]
    public async Task C07_StaffCommandRequiresIdempotencyKey()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C07 key required");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"key-{Guid.NewGuid():N}@example.test"));
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        using var response = await F1bTestHelper.StaffCommandAsync(setup.LegalReviewer,
            $"/api/v1/copyright/cases/{item.Id}/restriction", F1bTestHelper.Restriction(1));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("idempotency_key_required", await F1bTestHelper.ProblemCodeAsync(response));
        Assert.Equal(1, (await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, item.Id)).Version);
    }

    [Fact]
    public async Task C07_ReplayReturnsCachedVersionTwoWithoutDuplicateSideEffects()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C07 replay");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"replay-{Guid.NewGuid():N}@example.test"));
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        var body = F1bTestHelper.Restriction(1);
        var first = await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction", body, "same-command");
        Assert.Equal(2, first.Version);
        var counts = await SideEffectCountsAsync(setup.Author.UserId, item.Id);
        using var replay = await F1bTestHelper.StaffCommandAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction", body, "same-command");
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        var cached = await replay.Content.ReadFromJsonAsync<CopyrightCaseStaffDto>(TestJson.Options);
        Assert.Equal(2, cached!.Version);
        Assert.Equal(first.Events.Count, cached.Events.Count);
        Assert.Equal(counts, await SideEffectCountsAsync(setup.Author.UserId, item.Id));
    }

    [Fact]
    public async Task C07_SameKeyWithDifferentPayloadReturns409WithoutChanges()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C07 mismatch");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"mismatch-{Guid.NewGuid():N}@example.test"));
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction",
            F1bTestHelper.Restriction(1), "mismatch-key");
        using var response = await F1bTestHelper.StaffCommandAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction",
            F1bTestHelper.Restriction(2, "legalHold"), "mismatch-key");
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("idempotency_payload_mismatch", await F1bTestHelper.ProblemCodeAsync(response));
        Assert.Equal(2, (await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, item.Id)).Version);
    }

    [Fact]
    public async Task C07_StaleExpectedVersionReturns409()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C07 version");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"version-{Guid.NewGuid():N}@example.test"));
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        using var response = await F1bTestHelper.StaffCommandAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction",
            F1bTestHelper.Restriction(99), "stale-version");
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("version_conflict", await F1bTestHelper.ProblemCodeAsync(response));
        Assert.Equal(1, (await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, item.Id)).Version);
    }

    [Fact]
    public async Task C08_LegalHoldRequiresTerritory()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C08 territory");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"territory-{Guid.NewGuid():N}@example.test"));
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        using var response = await F1bTestHelper.StaffCommandAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction",
            new { expectedVersion = 1, mode = "legalHold", reasonText = "Правовое удержание материала", territory = " ", legalBasis = "Судебный запрет" }, "empty-territory");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("legal_hold_fields_required", await F1bTestHelper.ProblemCodeAsync(response));
    }

    [Fact]
    public async Task C08_LegalHoldSurvivesExpiryAndReviewDate()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C08 review date");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"review-{Guid.NewGuid():N}@example.test"));
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        var reviewBy = DateTimeOffset.UtcNow.AddDays(1);
        var updated = await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction",
            new { expectedVersion = 1, mode = "temporaryMoratorium", reasonText = "Мораторий перед правовым удержанием" }, "c08-linked");
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction",
            new { expectedVersion = 2, mode = "legalHold", reasonText = "Правовое удержание материала", territory = "RU", legalBasis = "Судебный запрет", reviewBy = reviewBy.ToString("O") }, "c08-hold");
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IMoratoriumExpiryProcessor>().ProcessExpiredAsync(reviewBy.AddDays(30));
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        var hold = await db.Set<LegalHold>().SingleAsync(x => x.CaseId == item.Id);
        Assert.Null(hold.LiftedAt);
        Assert.Equal(HttpStatusCode.NotFound, (await setup.Author.Client.GetAsync($"/api/v1/public/works/{setup.Work.Work.Slug}")).StatusCode);
    }

    [Fact]
    public async Task C08_RestoreIsBlockedUntilLegalHoldIsExplicitlyCleared()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C08 blocked restore");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"blocked-{Guid.NewGuid():N}@example.test"));
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction",
            F1bTestHelper.Restriction(1, "legalHold"), "hold-restore");
        using (var response = await F1bTestHelper.StaffCommandAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction",
                   F1bTestHelper.Restriction(2, "restoreTarget"), "restore-before-clear"))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("legal_hold_still_active", await F1bTestHelper.ProblemCodeAsync(response));
        }
        using (var empty = await F1bTestHelper.StaffCommandAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction",
                   new { expectedVersion = 2, mode = "clearLegalHold", reasonText = " " }, "empty-clear"))
            Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        var cleared = await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction",
            F1bTestHelper.Restriction(2, "clearLegalHold"), "clear-hold");
        Assert.NotNull(Assert.Single(cleared.LegalHolds).LiftedAt);
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction",
            F1bTestHelper.Restriction(3, "restoreTarget"), "restore-after-clear");
        Assert.Equal(HttpStatusCode.OK, (await setup.Author.Client.GetAsync($"/api/v1/public/works/{setup.Work.Work.Slug}")).StatusCode);
    }

    [Fact]
    public async Task C08_SecondCaseKeepsWorkHiddenAfterFirstCaseRestore()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C08 two cases");
        var firstAccepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"first-{Guid.NewGuid():N}@example.test"));
        var secondAccepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"second-{Guid.NewGuid():N}@example.test"));
        var first = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, firstAccepted.CaseNumber);
        var second = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, secondAccepted.CaseNumber);
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{first.Id}/restriction", F1bTestHelper.Restriction(1), "first-disable");
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{second.Id}/restriction", F1bTestHelper.Restriction(1), "second-disable");
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{first.Id}/restriction", F1bTestHelper.Restriction(2, "restoreTarget"), "first-restore");
        Assert.Equal(HttpStatusCode.NotFound, (await setup.Author.Client.GetAsync($"/api/v1/public/works/{setup.Work.Work.Slug}")).StatusCode);
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{second.Id}/restriction", F1bTestHelper.Restriction(2, "restoreTarget"), "second-restore");
        Assert.Equal(HttpStatusCode.OK, (await setup.Author.Client.GetAsync($"/api/v1/public/works/{setup.Work.Work.Slug}")).StatusCode);
    }

    [Fact]
    public async Task C02_NewPublishedVersionDoesNotBypassTargetRestriction()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C02 new version");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"new-version-{Guid.NewGuid():N}@example.test"));
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction", F1bTestHelper.Restriction(1), "new-version-disable");
        var newVersion = await D1TestHelper.SaveDraftAsync(setup.Author, setup.Work.Part.Id, D1TestHelper.TextBlock("Новая публичная редакция"));
        await D1TestHelper.PublishAsync(setup.Author, setup.Moderator, setup.Work.Work.Id);
        Assert.NotEqual(setup.Work.Version.Id, newVersion.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await setup.Author.Client.GetAsync($"/api/v1/public/works/{setup.Work.Work.Slug}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await setup.Author.Client.GetAsync($"/api/v1/reader/works/{setup.Work.Work.Id}/parts/{setup.Work.Part.Id}/content")).StatusCode);
    }

    [Fact]
    public async Task C11_ActiveRestrictionBlocksAuthorDeleteButHardDeleteAfterRestorePreservesCase()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C11 hard delete traces");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"delete-{Guid.NewGuid():N}@example.test"));
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction", F1bTestHelper.Restriction(1), "delete-disable");
        using (var blocked = await setup.Author.Client.PostAsJsonAsync($"/api/v1/studio/works/{setup.Work.Work.Id}/deletion-preview", new { mode = "hard" }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
            Assert.Equal("copyright_restriction_active", await F1bTestHelper.ProblemCodeAsync(blocked));
        }
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction", F1bTestHelper.Restriction(2, "restoreTarget"), "delete-restore");
        using var previewResponse = await setup.Author.Client.PostAsJsonAsync($"/api/v1/studio/works/{setup.Work.Work.Id}/deletion-preview", new { mode = "hard" });
        Assert.Equal(HttpStatusCode.OK, previewResponse.StatusCode);
        var preview = await previewResponse.Content.ReadFromJsonAsync<DeletionPreviewDto>(TestJson.Options);
        using var deleted = await setup.Author.Client.PostAsJsonAsync($"/api/v1/studio/works/{setup.Work.Work.Id}/hard-delete",
            new { confirmationToken = preview!.ConfirmationToken, exactTitle = setup.Work.Work.Title, password = TestAccount.Password });
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        var preserved = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, item.Id);
        Assert.NotEmpty(preserved.Targets);
        Assert.NotEmpty(preserved.Events);
        Assert.NotEmpty(preserved.Declarations);
    }

    private async Task<(int Events, int Outbox, int Notifications)> SideEffectCountsAsync(Guid userId, Guid caseId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        return (await db.Set<CaseEvent>().CountAsync(x => x.CaseId == caseId),
            await db.Set<NotificationOutboxMessage>().CountAsync(),
            await db.Set<NotificationItem>().CountAsync(x => x.UserId == userId && x.Type == "copyright"));
    }
}
