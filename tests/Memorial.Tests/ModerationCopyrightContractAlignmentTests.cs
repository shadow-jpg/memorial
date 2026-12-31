using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Moderation.Domain.Copyright;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class ModerationCopyrightContractAlignmentTests(MediaApiFactory factory) : IClassFixture<MediaApiFactory>
{
    [Fact]
    public async Task IsolatedLegalReviewerCanRunAngularRestrictionCommandsButModeratorCannot()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "LegalReviewer only contract");
        using var legalReviewer = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.LegalReviewer]);
        using (var account = await legalReviewer.Client.GetAsync("/api/v1/account/me"))
        using (var json = await ReadJson(account, HttpStatusCode.OK))
        {
            var roles = json.RootElement.GetProperty("roles").EnumerateArray().Select(item => item.GetString()).ToArray();
            Assert.Contains(MemorialRoles.LegalReviewer, roles);
            Assert.DoesNotContain(MemorialRoles.Admin, roles);
        }

        var accepted = await F1bTestHelper.SubmitAsync(factory,
            F1bTestHelper.Request(setup.Work, $"legal-only-{Guid.NewGuid():N}@example.test"));
        using (var response = await legalReviewer.Client.GetAsync(
                   $"/api/v1/copyright/cases/by-number/{accepted.CaseNumber}"))
        using (var json = await ReadJson(response, HttpStatusCode.OK))
        {
            AssertStaffCollections(json.RootElement);
            Assert.Equal("work", json.RootElement.GetProperty("targets")[0].GetProperty("targetType").GetString());
            Assert.Equal(JsonValueKind.Array, json.RootElement.GetProperty("legalHolds").ValueKind);
        }

        var staff = await F1bTestHelper.StaffCaseAsync(legalReviewer, accepted.CaseNumber);
        using (var response = await F1bTestHelper.StaffCommandAsync(legalReviewer,
                   $"/api/v1/copyright/cases/{staff.Id}/restriction",
                   F1bTestHelper.Restriction(1, "temporaryMoratorium"), "angular-legal-only-moratorium"))
        using (var json = await ReadJson(response, HttpStatusCode.OK))
        {
            AssertStaffCollections(json.RootElement);
            Assert.Equal("temporarilyDisabled", json.RootElement.GetProperty("targetAction").GetString());
            Assert.Equal(JsonValueKind.String,
                json.RootElement.GetProperty("targets")[0].GetProperty("linkedMoratoriumId").ValueKind);
        }

        using (var response = await F1bTestHelper.StaffCommandAsync(legalReviewer,
                   $"/api/v1/copyright/cases/{staff.Id}/restriction",
                   F1bTestHelper.Restriction(2, "legalHold"), "angular-legal-only-hold"))
        using (var json = await ReadJson(response, HttpStatusCode.OK))
        {
            var hold = Assert.Single(json.RootElement.GetProperty("legalHolds").EnumerateArray());
            foreach (var field in new[]
                     {
                         "id", "targetType", "targetId", "basis", "territory", "reviewBy", "startsAt", "liftedAt", "liftReason"
                     })
                Assert.True(hold.TryGetProperty(field, out _), $"Missing legalHolds[].{field}");
            Assert.Equal(JsonValueKind.Null, hold.GetProperty("liftedAt").ValueKind);
            Assert.Equal(JsonValueKind.Null, hold.GetProperty("liftReason").ValueKind);
        }

        using (var response = await F1bTestHelper.StaffCommandAsync(legalReviewer,
                   $"/api/v1/copyright/cases/{staff.Id}/restriction",
                   F1bTestHelper.Restriction(3, "restoreTarget"), "angular-restore-blocked"))
        using (var json = await ReadJson(response, HttpStatusCode.Conflict))
            Assert.Equal("legal_hold_still_active", json.RootElement.GetProperty("code").GetString());

        using (var response = await F1bTestHelper.StaffCommandAsync(legalReviewer,
                   $"/api/v1/copyright/cases/{staff.Id}/restriction",
                   F1bTestHelper.Restriction(99, "clearLegalHold"), "angular-version-conflict"))
        using (var json = await ReadJson(response, HttpStatusCode.Conflict))
            Assert.Equal("version_conflict", json.RootElement.GetProperty("code").GetString());

        using (var list = await setup.Moderator.Client.GetAsync("/api/v1/copyright/cases"))
            Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        using (var contacts = await setup.Moderator.Client.GetAsync($"/api/v1/copyright/cases/{staff.Id}/contacts"))
            Assert.Equal(HttpStatusCode.Forbidden, contacts.StatusCode);
        using (var restriction = await F1bTestHelper.StaffCommandAsync(setup.Moderator,
                   $"/api/v1/copyright/cases/{staff.Id}/restriction",
                   F1bTestHelper.Restriction(3, "clearLegalHold"), "moderator-must-not-clear-hold"))
            Assert.Equal(HttpStatusCode.Forbidden, restriction.StatusCode);
    }

    [Fact]
    public async Task AngularPartyViewMultipartEvidenceAndDownloadMatchRealServer()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "Angular evidence contract");
        var email = $"evidence-angular-{Guid.NewGuid():N}@example.test";
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, email));
        var tokens = await F1bTestHelper.TokensAsync(factory, email);
        using var claimant = ApiClient.Create(factory);

        using (var request = new HttpRequestMessage(HttpMethod.Get,
                   $"/api/v1/public/copyright/cases/{accepted.CaseNumber}/view"))
        {
            request.Headers.Add("X-Case-Access-Token", tokens.AccessToken);
            using var response = await claimant.SendAsync(request);
            using var json = await ReadJson(response, HttpStatusCode.OK);
            var root = json.RootElement;
            Assert.Equal("claimant", root.GetProperty("viewerRole").GetString());
            Assert.Equal("work", root.GetProperty("targets")[0].GetProperty("targetType").GetString());
            foreach (var collection in new[] { "targets", "evidence", "messages", "events", "counterNotices", "legalHolds" })
                Assert.Equal(JsonValueKind.Array, root.GetProperty(collection).ValueKind);
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.True(response.Headers.CacheControl?.Private);
            Assert.DoesNotContain("storageKey", json.RootElement.GetRawText(), StringComparison.Ordinal);
        }

        Guid evidenceId;
        using (var form = new MultipartFormDataContent())
        {
            using var file = new ByteArrayContent(Encoding.UTF8.GetBytes("Angular exact multipart evidence"));
            file.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
            form.Add(file, "file", "angular-proof.txt");
            using var response = await claimant.SendWithXsrfAsync(HttpMethod.Post,
                $"/api/v1/public/copyright/cases/{accepted.CaseNumber}/evidence", form,
                ("X-Case-Access-Token", tokens.AccessToken));
            using var json = await ReadJson(response, HttpStatusCode.Created);
            evidenceId = json.RootElement.GetProperty("id").GetGuid();
            Assert.Equal("formatChecked", json.RootElement.GetProperty("scanStatus").GetString());
            Assert.False(json.RootElement.GetProperty("sharedWithOtherParty").GetBoolean());
            Assert.Equal("text/plain", json.RootElement.GetProperty("contentType").GetString());
            Assert.False(json.RootElement.TryGetProperty("storageKey", out _));
        }

        using (var response = await setup.LegalReviewer.Client.PostAsJsonAsync(
                   $"/api/v1/copyright/evidence/{evidenceId}/share", new { }))
        using (var json = await ReadJson(response, HttpStatusCode.OK))
            Assert.True(json.RootElement.GetProperty("sharedWithOtherParty").GetBoolean());

        var authorView = await F1bTestHelper.PartyViewAsync(setup.Author.Client, accepted.CaseNumber);
        Assert.Contains(authorView.Evidence, item => item.Id == evidenceId && item.SharedWithOtherParty);
        using (var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/copyright/evidence/{evidenceId}/download"))
        {
            request.Headers.Add("X-Case-Access-Token", tokens.AccessToken);
            using var response = await claimant.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.True(response.Headers.CacheControl?.Private);
            Assert.StartsWith("attachment", response.Content.Headers.ContentDisposition?.ToString());
            Assert.Equal("Angular exact multipart evidence", await response.Content.ReadAsStringAsync());
        }

        using (var wrongRequest = new HttpRequestMessage(HttpMethod.Get,
                   $"/api/v1/public/copyright/cases/{accepted.CaseNumber}/view"))
        {
            wrongRequest.Headers.Add("X-Case-Access-Token", "definitely-not-the-case-token");
            using var wrong = await claimant.SendAsync(wrongRequest);
            using var json = await ReadJson(wrong, HttpStatusCode.Forbidden);
            Assert.Equal("case_access_denied", json.RootElement.GetProperty("code").GetString());
            Assert.DoesNotContain(accepted.CaseNumber, json.RootElement.GetRawText(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task AngularMoratoriumMemoryBookMetricsAndErrorCodesMatchRealJson()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await E1TestHelper.CreatePublishedWorkAsync(factory, author, moderator, "Moderation Angular contract");
        var memoryText = $"Angular memory entry {Guid.NewGuid():N}";

        using (var response = await author.Client.PostAsJsonAsync("/api/v1/memorial/memory-book", new
        {
            text = memoryText,
            website = (string?)null,
            idempotencyKey = $"memory-{Guid.NewGuid():N}"
        }))
        using (var json = await ReadJson(response, HttpStatusCode.Accepted))
        {
            Assert.Equal("pending", json.RootElement.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.String, json.RootElement.GetProperty("message").ValueKind);
        }
        using (var response = await moderator.Client.GetAsync("/api/v1/moderation/memory-book?status=pending"))
        using (var json = await ReadJson(response, HttpStatusCode.OK))
        {
            var entry = json.RootElement.GetProperty("items").EnumerateArray()
                .Single(item => item.GetProperty("text").GetString() == memoryText);
            Assert.Equal("pending", entry.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Null, entry.GetProperty("moderatedAt").ValueKind);
            var id = entry.GetProperty("id").GetGuid();
            using var approve = await moderator.Client.PostAsJsonAsync(
                $"/api/v1/moderation/memory-book/{id}/approve", new { note = (string?)null });
            using var approvedJson = await ReadJson(approve, HttpStatusCode.OK);
            Assert.Equal("approved", approvedJson.RootElement.GetProperty("status").GetString());
        }
        using (var response = await author.Client.GetAsync("/api/v1/public/memorial/memory-book"))
        using (var json = await ReadJson(response, HttpStatusCode.OK))
            Assert.Contains(json.RootElement.GetProperty("items").EnumerateArray(),
                item => item.GetProperty("text").GetString() == memoryText);

        Guid moratoriumId;
        using (var response = await moderator.Client.SendWithXsrfAsync(HttpMethod.Post,
                   "/api/v1/moderation/moratoriums", JsonContent.Create(new
                   {
                       targetType = "work",
                       targetId = published.Work.Id,
                       reasonCode = "rights-claim",
                       reasonText = "Проверка точного Angular payload",
                       internalNote = "SECRET_INTERNAL_NOTE",
                       durationHours = 48,
                       isIndefinite = false,
                       workVersionId = (Guid?)null,
                       startsAt = (DateTimeOffset?)null
                   }), ("Idempotency-Key", $"moratorium-{Guid.NewGuid():N}")))
        using (var json = await ReadJson(response, HttpStatusCode.Created))
        {
            moratoriumId = json.RootElement.GetProperty("id").GetGuid();
            var history = Assert.Single(json.RootElement.GetProperty("history").EnumerateArray());
            Assert.Equal("Проверка точного Angular payload", history.GetProperty("note").GetString());
            Assert.Equal("created", history.GetProperty("eventType").GetString());
            Assert.Equal(JsonValueKind.Null, history.GetProperty("oldEndsAt").ValueKind);
            Assert.Equal(JsonValueKind.String, history.GetProperty("newEndsAt").ValueKind);
        }

        using (var response = await author.Client.GetAsync("/api/v1/moderation/moratoriums/mine"))
        using (var json = await ReadJson(response, HttpStatusCode.OK))
        {
            var item = Assert.Single(json.RootElement.EnumerateArray());
            Assert.Equal(moratoriumId, item.GetProperty("id").GetGuid());
            Assert.False(item.TryGetProperty("internalNote", out _));
            Assert.False(item.TryGetProperty("createdBy", out _));
            Assert.DoesNotContain("SECRET_INTERNAL_NOTE", json.RootElement.GetRawText(), StringComparison.Ordinal);
        }
        using (var forbidden = await author.Client.PostAsJsonAsync(
                   $"/api/v1/moderation/moratoriums/{moratoriumId}/lift", new { reason = "Автор не должен снять" }))
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using (var response = await moderator.Client.SendWithXsrfAsync(HttpMethod.Post,
                   "/api/v1/moderation/moratoriums", JsonContent.Create(new
                   {
                       targetType = "work",
                       targetId = published.Work.Id,
                       reasonCode = "rights-claim",
                       reasonText = "Слишком короткий срок",
                       durationHours = 11
                   }), ("Idempotency-Key", $"short-{Guid.NewGuid():N}")))
        using (var json = await ReadJson(response, HttpStatusCode.BadRequest))
            Assert.Equal("moratorium_duration_out_of_range", json.RootElement.GetProperty("code").GetString());

        using (var response = await moderator.Client.PostAsJsonAsync(
                   $"/api/v1/moderation/moratoriums/{moratoriumId}/extend",
                   new { durationHours = 24, isIndefinite = false, reasonText = "Продление из Angular" }))
        using (var json = await ReadJson(response, HttpStatusCode.OK))
        {
            var last = json.RootElement.GetProperty("history").EnumerateArray().Last();
            Assert.Equal("Продление из Angular", last.GetProperty("note").GetString());
            Assert.Equal(JsonValueKind.String, last.GetProperty("oldEndsAt").ValueKind);
            Assert.Equal(JsonValueKind.String, last.GetProperty("newEndsAt").ValueKind);
        }

        using (var response = await moderator.Client.GetAsync("/api/v1/moderation/metrics"))
        using (var json = await ReadJson(response, HttpStatusCode.OK))
        {
            var root = json.RootElement;
            foreach (var field in new[]
                     {
                         "generatedAt", "queueSize", "pendingSubmissionsCount", "pendingMemoryBookCount", "pendingAppealsCount",
                         "medianFirstDecisionHours", "p95FirstDecisionHours", "appealOverturnRate", "sampleSizeDecisions",
                         "sampleSizeAppeals", "note"
                     })
                Assert.True(root.TryGetProperty(field, out _), $"Missing metrics.{field}");
            Assert.Equal(JsonValueKind.String, root.GetProperty("note").ValueKind);
            Assert.Equal(JsonValueKind.Number, root.GetProperty("queueSize").ValueKind);
        }
        using (var response = await moderator.Client.GetAsync($"/api/v1/moderation/reputation/{author.UserId}"))
        using (var json = await ReadJson(response, HttpStatusCode.OK))
        {
            Assert.Equal(author.UserId, json.RootElement.GetProperty("userId").GetGuid());
            Assert.Equal(JsonValueKind.Number, json.RootElement.GetProperty("confirmedViolations").ValueKind);
            Assert.Equal(JsonValueKind.Number, json.RootElement.GetProperty("overturnedDecisions").ValueKind);
            Assert.Equal(JsonValueKind.Number, json.RootElement.GetProperty("appealsDecided").ValueKind);
            Assert.Equal(JsonValueKind.String, json.RootElement.GetProperty("note").ValueKind);
        }
    }

    [Fact]
    public async Task AnonymousComplaintCannotCapturePrivateDraftSnapshot()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var guest = ApiClient.Create(factory);
        var draft = await D1TestHelper.CreateWorkAsync(author, "Private draft copyright target");
        var part = await D1TestHelper.CreatePartAsync(author, draft.Id);
        var secret = $"PRIVATE_DRAFT_SNAPSHOT_{Guid.NewGuid():N}";
        await D1TestHelper.SaveDraftAsync(author, part.Id, D1TestHelper.TextBlock(secret));

        using var response = await guest.PostAsJsonAsync("/api/v1/public/copyright/cases", new
        {
            claimantPublicName = "Anonymous Claimant",
            claimantEmail = $"draft-privacy-{Guid.NewGuid():N}@example.test",
            claimantPhone = (string?)null,
            claimantAddress = (string?)null,
            claimedWorkTitle = "Claimed original",
            claimedWorkAuthor = "Original author",
            firstPublicationSource = "Original bibliography",
            rightsBasis = "Privacy regression check",
            registrationInfo = (string?)null,
            licenseInfo = (string?)null,
            targets = new[]
            {
                new
                {
                    url = $"/works/{draft.Slug}",
                    workPartId = (Guid?)null,
                    blockId = (string?)null,
                    mediaAssetId = (Guid?)null,
                    fragmentDescription = "Must not capture private draft"
                }
            },
            evidenceReferences = Array.Empty<object>(),
            declarationVersion = "1.0",
            declarationSignature = "Anonymous Claimant",
            goodFaithConfirmed = true,
            authorityConfirmed = true,
            sharingSummaryConfirmed = true,
            jurisdictionProfile = "dmca",
            website = ""
        });
        using (var json = await ReadJson(response, HttpStatusCode.NotFound))
            Assert.Equal("target_not_found", json.RootElement.GetProperty("code").GetString());

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.Equal(0, await db.Set<CaseTarget>().CountAsync(target => target.WorkId == draft.Id));
        Assert.False(await db.Set<CaseTarget>().AnyAsync(target => target.ContentSnapshot.Contains(secret)));
    }

    private static void AssertStaffCollections(JsonElement root)
    {
        foreach (var collection in new[]
                 {
                     "parties", "targets", "evidence", "declarations", "counterNotices", "courtActions", "legalHolds",
                     "appeals", "events", "messages"
                 })
            Assert.Equal(JsonValueKind.Array, root.GetProperty(collection).ValueKind);
    }

    private static async Task<JsonDocument> ReadJson(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected,
            $"Expected {(int)expected}, got {(int)response.StatusCode}. Body: {body}");
        return JsonDocument.Parse(body);
    }
}
