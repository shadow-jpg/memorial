using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Moderation.Application.Copyright;
using Memorial.Api.Modules.Moderation.Domain;
using Memorial.Api.Modules.Moderation.Domain.Copyright;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class CopyrightCounterNoticeAndAppealTests(MediaApiFactory factory) : IClassFixture<MediaApiFactory>
{
    [Fact]
    public async Task C09_OwnerCanSubmitCounterNoticeByCookie()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C09 owner counter");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"counter-{Guid.NewGuid():N}@example.test"));
        using var response = await setup.Author.Client.PostAsJsonAsync(
            $"/api/v1/public/copyright/cases/{accepted.CaseNumber}/counter-notice", new { objectionText = F1bTestHelper.Objection });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var notice = await response.Content.ReadFromJsonAsync<CounterNoticeDto>(TestJson.Options);
        Assert.Equal(CounterNoticeStatus.Submitted, notice!.Status);
        Assert.Equal(F1bTestHelper.Objection, notice.Text);
        Assert.Null(notice.ForwardedAt);
    }

    [Fact]
    public async Task C09_ClaimantTokenAndNonOwnerCannotSubmitCounterNotice()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C09 counter access");
        var email = $"counter-access-{Guid.NewGuid():N}@example.test";
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, email));
        var tokens = await F1bTestHelper.TokensAsync(factory, email);
        using var guest = ApiClient.Create(factory);
        using (var anonymous = await guest.PostAsJsonAsync($"/api/v1/public/copyright/cases/{accepted.CaseNumber}/counter-notice",
                   new { objectionText = F1bTestHelper.Objection }))
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        using (var claimant = await guest.SendWithXsrfAsync(HttpMethod.Post,
                   $"/api/v1/public/copyright/cases/{accepted.CaseNumber}/counter-notice",
                   JsonContent.Create(new { objectionText = F1bTestHelper.Objection }), ("X-Case-Access-Token", tokens.AccessToken)))
            Assert.Equal(HttpStatusCode.Forbidden, claimant.StatusCode);
        var outsider = await D1TestHelper.CreateUserAsync(factory);
        using var nonOwner = await outsider.Client.PostAsJsonAsync($"/api/v1/public/copyright/cases/{accepted.CaseNumber}/counter-notice",
            new { objectionText = F1bTestHelper.Objection });
        Assert.Equal(HttpStatusCode.Forbidden, nonOwner.StatusCode);
        var staff = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        Assert.Empty(staff.CounterNotices);
    }

    [Fact]
    public async Task C09_DmcaCounterNoticeRequiresAllDeclarations()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C09 dmca declarations");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"dmca-{Guid.NewGuid():N}@example.test"));
        using var response = await setup.Author.Client.PostAsJsonAsync($"/api/v1/public/copyright/cases/{accepted.CaseNumber}/counter-notice",
            new { objectionText = F1bTestHelper.Objection, includeDmcaCounterNotice = true, penaltyOfPerjuryConfirmed = false });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("dmca_declarations_required", await F1bTestHelper.ProblemCodeAsync(response));
    }

    [Fact]
    public async Task C09_ForwardUsesTenToFourteenBusinessDaysAndSharesTextOnlyAfterReview()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C09 business days");
        var email = $"window-{Guid.NewGuid():N}@example.test";
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, email));
        var tokens = await F1bTestHelper.TokensAsync(factory, email);
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction", F1bTestHelper.Restriction(1), "window-disable");
        await SubmitCounterAsync(setup, accepted.CaseNumber);
        using var claimant = ApiClient.Create(factory);
        var before = await F1bTestHelper.PartyViewAsync(claimant, accepted.CaseNumber, tokens.AccessToken);
        Assert.Null(Assert.Single(before.CounterNotices).Text);
        var forwarded = await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/counter-notice/review",
            new { expectedVersion = 2, counterNoticeId = before.CounterNotices[0].Id, action = "forward", note = "Проверено" }, "window-forward");
        var notice = Assert.Single(forwarded.CounterNotices);
        Assert.Equal(CounterNoticeStatus.Forwarded, notice.Status);
        Assert.NotNull(notice.EarliestReinstatementDate);
        Assert.NotNull(notice.LatestReinstatementDate);
        Assert.Equal(10, CountBusinessDaysExclusive(notice.ForwardedAt!.Value, notice.EarliestReinstatementDate!.Value));
        Assert.Equal(14, CountBusinessDaysExclusive(notice.ForwardedAt.Value, notice.LatestReinstatementDate!.Value));
        Assert.Equal(4, CountBusinessDaysExclusive(notice.EarliestReinstatementDate.Value, notice.LatestReinstatementDate.Value));
        var after = await F1bTestHelper.PartyViewAsync(claimant, accepted.CaseNumber, tokens.AccessToken);
        Assert.Equal(F1bTestHelper.Objection, Assert.Single(after.CounterNotices).Text);
    }

    [Fact]
    public async Task C09_ProcessorDoesNotRestoreEarlyAndCompletesAtEarliestDate()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C09 processor");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"processor-{Guid.NewGuid():N}@example.test"));
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction", F1bTestHelper.Restriction(1), "processor-disable");
        var notice = await SubmitCounterAsync(setup, accepted.CaseNumber);
        var forwarded = await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/counter-notice/review",
            new { expectedVersion = 2, counterNoticeId = notice.Id, action = "forward", note = "Проверено" }, "processor-forward");
        var earliest = forwarded.CounterNotices.Single().EarliestReinstatementDate!.Value;
        using var scope = factory.Services.CreateScope();
        var processor = scope.ServiceProvider.GetRequiredService<ICopyrightReinstatementProcessor>();
        Assert.Equal(0, await processor.ProcessDueReinstatementsAsync(earliest.AddMinutes(-1)));
        Assert.Equal(HttpStatusCode.NotFound, (await setup.Author.Client.GetAsync($"/api/v1/public/works/{setup.Work.Work.Slug}")).StatusCode);
        Assert.Equal(1, await processor.ProcessDueReinstatementsAsync(earliest));
        var completed = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, item.Id);
        Assert.Equal(CounterNoticeStatus.Completed, completed.CounterNotices.Single().Status);
        Assert.Equal(CaseResolution.Reinstated, completed.Resolution);
        Assert.Equal(HttpStatusCode.OK, (await setup.Author.Client.GetAsync($"/api/v1/public/works/{setup.Work.Work.Slug}")).StatusCode);
    }

    [Fact]
    public async Task C09_LegalHoldLeavesScheduledStateUntilClearedThenRepeatCompletes()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C09 scheduled hold");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"scheduled-{Guid.NewGuid():N}@example.test"));
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction", F1bTestHelper.Restriction(1, "legalHold"), "scheduled-hold");
        var notice = await SubmitCounterAsync(setup, accepted.CaseNumber);
        var forwarded = await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/counter-notice/review",
            new { expectedVersion = 2, counterNoticeId = notice.Id, action = "forward", note = "Проверено" }, "scheduled-forward");
        var earliest = forwarded.CounterNotices.Single().EarliestReinstatementDate!.Value;
        using (var scope = factory.Services.CreateScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<ICopyrightReinstatementProcessor>();
            Assert.Equal(0, await processor.ProcessDueReinstatementsAsync(earliest));
        }
        var scheduled = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, item.Id);
        Assert.Equal(CounterNoticeStatus.ReinstatementScheduled, scheduled.CounterNotices.Single().Status);
        Assert.Null(scheduled.LegalHolds.Single().LiftedAt);
        Assert.Equal(HttpStatusCode.NotFound, (await setup.Author.Client.GetAsync($"/api/v1/public/works/{setup.Work.Work.Slug}")).StatusCode);
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction",
            F1bTestHelper.Restriction(3, "clearLegalHold"), "scheduled-clear");
        using (var scope = factory.Services.CreateScope())
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<ICopyrightReinstatementProcessor>().ProcessDueReinstatementsAsync(earliest));
        var completed = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, item.Id);
        Assert.Equal(CounterNoticeStatus.Completed, completed.CounterNotices.Single().Status);
        Assert.Equal(HttpStatusCode.OK, (await setup.Author.Client.GetAsync($"/api/v1/public/works/{setup.Work.Work.Slug}")).StatusCode);
    }

    [Fact]
    public async Task C09_GeneralJurisdictionDoesNotGetDmcaDates()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C09 general");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work,
            $"general-{Guid.NewGuid():N}@example.test", jurisdiction: "general"));
        var notice = await SubmitCounterAsync(setup, accepted.CaseNumber);
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        var forwarded = await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/counter-notice/review",
            new { expectedVersion = 1, counterNoticeId = notice.Id, action = "forward", note = "Проверено" }, "general-forward");
        Assert.Null(forwarded.CounterNotices.Single().EarliestReinstatementDate);
        Assert.Null(forwarded.CounterNotices.Single().LatestReinstatementDate);
    }

    [Fact]
    public async Task C09_ActiveCourtActionBlocksUntilClear()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C09 court");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"court-{Guid.NewGuid():N}@example.test"));
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction", F1bTestHelper.Restriction(1), "court-disable");
        var notice = await SubmitCounterAsync(setup, accepted.CaseNumber);
        var forwarded = await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/counter-notice/review",
            new { expectedVersion = 2, counterNoticeId = notice.Id, action = "forward", note = "Проверено" }, "court-forward");
        var court = await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/court-action",
            new { expectedVersion = 3, reference = "Дело А40-123/2026", notes = "Уведомление получено" }, "court-report");
        Assert.Equal(CounterNoticeStatus.CourtActionReported, court.CounterNotices.Single().Status);
        Assert.Single(court.CourtActions);
        var earliest = forwarded.CounterNotices.Single().EarliestReinstatementDate!.Value;
        using (var scope = factory.Services.CreateScope())
            Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<ICopyrightReinstatementProcessor>().ProcessDueReinstatementsAsync(earliest.AddDays(365)));
        Assert.Equal(HttpStatusCode.NotFound, (await setup.Author.Client.GetAsync($"/api/v1/public/works/{setup.Work.Work.Slug}")).StatusCode);
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/court-action/clear",
            new { expectedVersion = 4, reason = "Судебное уведомление отозвано" }, "court-clear");
        using (var scope = factory.Services.CreateScope())
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<ICopyrightReinstatementProcessor>().ProcessDueReinstatementsAsync(earliest.AddDays(365)));
        Assert.Equal(HttpStatusCode.OK, (await setup.Author.Client.GetAsync($"/api/v1/public/works/{setup.Work.Work.Slug}")).StatusCode);
    }

    [Fact]
    public async Task C10_AppealRequiresDifferentReviewerAndRestoresReputationImmediately()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C10 appeal accepted");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"appeal-{Guid.NewGuid():N}@example.test"));
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction", F1bTestHelper.Restriction(1), "appeal-disable");
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/confirm-infringement",
            new { expectedVersion = 2, reason = "Подтверждено нарушение по материалам" }, "appeal-confirm");
        var appeal = await SubmitAppealAsync(setup.Author, accepted.CaseNumber);
        using (var same = await F1bTestHelper.StaffCommandAsync(setup.LegalReviewer, $"/api/v1/copyright/appeals/{appeal.AppealId}/resolve",
                   new { expectedVersion = 3, decision = "accepted", note = "Нельзя проверять своё решение" }, "same-reviewer"))
        {
            Assert.Equal(HttpStatusCode.Conflict, same.StatusCode);
            Assert.Equal("different_reviewer_required", await F1bTestHelper.ProblemCodeAsync(same));
        }
        var secondReviewer = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.LegalReviewer, MemorialRoles.Admin]);
        var resolved = await F1bTestHelper.CommandDtoAsync(secondReviewer, $"/api/v1/copyright/appeals/{appeal.AppealId}/resolve",
            new { expectedVersion = 3, decision = "accepted", note = "Ограничение было ошибочным" }, "different-reviewer");
        Assert.Equal(CaseResolution.Reinstated, resolved.Resolution);
        Assert.Equal(CaseStatus.Closed, resolved.CaseStatus);
        Assert.Equal("accepted", resolved.Appeals.Single().Status);
        Assert.Equal(HttpStatusCode.OK, (await setup.Author.Client.GetAsync($"/api/v1/public/works/{setup.Work.Work.Slug}")).StatusCode);
        Assert.Contains(setup.Work.Work.Slug, await setup.Author.Client.GetStringAsync("/sitemap.xml"));
        using var repeatResponse = await secondReviewer.Client.GetAsync($"/api/v1/copyright/users/{setup.Author.UserId}/repeat-assessment");
        Assert.Equal(0, (await repeatResponse.Content.ReadFromJsonAsync<RepeatAssessmentDto>(TestJson.Options))!.ConfirmedActiveViolations);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.True(await db.Set<UserReputationLedgerEntry>().Where(x => x.UserId == setup.Author.UserId).AllAsync(x => x.Reversed));
        Assert.Equal(0, await db.Set<UserReputationLedgerEntry>().CountAsync(x => x.UserId == setup.Author.UserId && !x.Reversed));
    }

    [Fact]
    public async Task C10_AcceptedAppealDoesNotClearIndependentLegalHold()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C10 independent hold");
        var firstAccepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"appeal-first-{Guid.NewGuid():N}@example.test"));
        var secondAccepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"appeal-second-{Guid.NewGuid():N}@example.test"));
        var first = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, firstAccepted.CaseNumber);
        var second = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, secondAccepted.CaseNumber);
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{first.Id}/restriction", F1bTestHelper.Restriction(1), "appeal-first-disable");
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{second.Id}/restriction", F1bTestHelper.Restriction(1, "legalHold"), "appeal-second-hold");
        var appeal = await SubmitAppealAsync(setup.Author, firstAccepted.CaseNumber);
        var reviewer = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.LegalReviewer, MemorialRoles.Admin]);
        await F1bTestHelper.CommandDtoAsync(reviewer, $"/api/v1/copyright/appeals/{appeal.AppealId}/resolve",
            new { expectedVersion = 2, decision = "accepted", note = "Ошибочное ограничение первого дела" }, "independent-accept");
        Assert.Equal(HttpStatusCode.NotFound, (await setup.Author.Client.GetAsync($"/api/v1/public/works/{setup.Work.Work.Slug}")).StatusCode);
        Assert.Null((await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, second.Id)).LegalHolds.Single().LiftedAt);
    }

    [Fact]
    public async Task C10_RejectedAppealDoesNotChangeRestrictions()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C10 appeal rejected");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"appeal-reject-{Guid.NewGuid():N}@example.test"));
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/restriction", F1bTestHelper.Restriction(1), "appeal-reject-disable");
        var appeal = await SubmitAppealAsync(setup.Author, accepted.CaseNumber);
        var reviewer = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.LegalReviewer, MemorialRoles.Admin]);
        var resolved = await F1bTestHelper.CommandDtoAsync(reviewer, $"/api/v1/copyright/appeals/{appeal.AppealId}/resolve",
            new { expectedVersion = 2, decision = "rejected", note = "Решение подтверждено материалами" }, "appeal-rejected");
        Assert.Equal("rejected", resolved.Appeals.Single().Status);
        Assert.Equal(CaseResolution.None, resolved.Resolution);
        Assert.Equal(HttpStatusCode.NotFound, (await setup.Author.Client.GetAsync($"/api/v1/public/works/{setup.Work.Work.Slug}")).StatusCode);
    }

    [Fact]
    public async Task StaffAppealsListIsFlatArrayAndRejectsUnknownStatus()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "Appeals list");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"appeals-list-{Guid.NewGuid():N}@example.test"));
        await SubmitAppealAsync(setup.Author, accepted.CaseNumber);
        using var response = await setup.LegalReviewer.Client.GetAsync("/api/v1/copyright/appeals?status=pending");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(TestJson.Options);
        Assert.Equal(JsonValueKind.Array, json.ValueKind);
        Assert.Contains(json.EnumerateArray(), x => x.GetProperty("caseNumber").GetString() == accepted.CaseNumber);
        using var invalid = await setup.LegalReviewer.Client.GetAsync("/api/v1/copyright/appeals?status=unknown");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public void BusinessCalendarSkipsWeekends()
    {
        var friday = new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);
        var first = BusinessCalendar.AddBusinessDays(friday, 1);
        Assert.Equal(DayOfWeek.Monday, first.DayOfWeek);
        var tenth = BusinessCalendar.AddBusinessDays(friday, 10);
        Assert.Equal(10, CountBusinessDaysExclusive(friday, tenth));
        Assert.Equal(4, CountBusinessDaysExclusive(tenth, BusinessCalendar.AddBusinessDays(friday, 14)));
    }

    private static async Task<CounterNoticeDto> SubmitCounterAsync(F1bSetup setup, string caseNumber)
    {
        using var response = await setup.Author.Client.PostAsJsonAsync($"/api/v1/public/copyright/cases/{caseNumber}/counter-notice",
            new { objectionText = F1bTestHelper.Objection });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CounterNoticeDto>(TestJson.Options))!;
    }

    private static async Task<AppealResponse> SubmitAppealAsync(TestAccount author, string caseNumber)
    {
        using var response = await author.Client.PostAsJsonAsync($"/api/v1/public/copyright/cases/{caseNumber}/appeals",
            new { text = "Прошу другого специалиста пересмотреть ограничение" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AppealResponse>(TestJson.Options))!;
    }

    private static int CountBusinessDaysExclusive(DateTimeOffset start, DateTimeOffset end)
    {
        var count = 0;
        for (var day = start.Date.AddDays(1); day <= end.Date; day = day.AddDays(1))
            if (day.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday) count++;
        return count;
    }
}
