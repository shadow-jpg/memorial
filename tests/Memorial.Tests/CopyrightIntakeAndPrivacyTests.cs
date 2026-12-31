using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Moderation.Application.Copyright;
using Memorial.Api.Modules.Moderation.Domain;
using Memorial.Api.Modules.Moderation.Domain.Copyright;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Memorial.Tests;

public sealed class CopyrightIntakeAndPrivacyTests(MediaApiFactory factory) : IClassFixture<MediaApiFactory>
{
    [Fact]
    public async Task C01_AnonymousComplaintReturns202OpaqueNumberAndNoPrivateFields()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C01 приём жалобы");
        var email = $"owner-{Guid.NewGuid():N}@example.test";
        using var client = ApiClient.Create(factory);
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, email), client);
        Assert.StartsWith("CR-", accepted.CaseNumber);
        Assert.False(Guid.TryParse(accepted.CaseNumber, out _));
        Assert.Equal("received", accepted.Status);
        var staff = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        Assert.Equal(CaseStatus.Received, staff.CaseStatus);
        using var response = await client.SendWithXsrfAsync(HttpMethod.Post, "/api/v1/public/copyright/cases",
            JsonContent.Create(F1bTestHelper.Request(setup.Work, email)), ("Idempotency-Key", $"repeat-{Guid.NewGuid():N}"));
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(email, raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("accessToken", raw);
        Assert.DoesNotContain("claimantEmail", raw);
    }

    [Fact]
    public async Task C01_PublicComplaintRequiresXsrf()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C01 xsrf");
        using var client = ApiClient.Create(factory);
        using var response = await client.PostWithoutAntiforgeryAsync("/api/v1/public/copyright/cases",
            JsonContent.Create(F1bTestHelper.Request(setup.Work, $"xsrf-{Guid.NewGuid():N}@example.test")));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task C01_FalseGoodFaithAndEmptyTargetsAreRejected()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C01 declarations");
        using var client = ApiClient.Create(factory);
        var badDeclaration = F1bTestHelper.Request(setup.Work, $"bad-{Guid.NewGuid():N}@example.test");
        badDeclaration.GoodFaithConfirmed = false;
        using (var response = await client.PostAsJsonAsync("/api/v1/public/copyright/cases", badDeclaration))
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var noTargets = F1bTestHelper.Request(setup.Work, $"empty-{Guid.NewGuid():N}@example.test");
        noTargets.Targets = [];
        using (var response = await client.PostAsJsonAsync("/api/v1/public/copyright/cases", noTargets))
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task C01_ForeignTargetAndUnknownSlugHaveDistinctErrors()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C01 targets");
        using var client = ApiClient.Create(factory);
        var foreign = F1bTestHelper.Request(setup.Work, $"foreign-{Guid.NewGuid():N}@example.test",
            targetUrl: "https://evil-other-site.example/page");
        using (var response = await client.PostAsJsonAsync("/api/v1/public/copyright/cases", foreign))
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("target_url_not_memorial", await F1bTestHelper.ProblemCodeAsync(response));
        }
        var missing = F1bTestHelper.Request(setup.Work, $"missing-{Guid.NewGuid():N}@example.test",
            targetUrl: "/works/nonexistent-slug-xyz");
        using (var response = await client.PostAsJsonAsync("/api/v1/public/copyright/cases", missing))
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("target_not_found", await F1bTestHelper.ProblemCodeAsync(response));
        }
    }

    [Fact]
    public async Task C01_JavascriptEvidenceIsRejectedButRegistrationIsOptional()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C01 evidence refs");
        using var client = ApiClient.Create(factory);
        var invalid = F1bTestHelper.Request(setup.Work, $"ref-{Guid.NewGuid():N}@example.test");
        invalid.EvidenceReferences = [new EvidenceReferenceRequest { Url = "javascript:alert(1)" }];
        using (var response = await client.PostAsJsonAsync("/api/v1/public/copyright/cases", invalid))
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("invalid_evidence_url", await F1bTestHelper.ProblemCodeAsync(response));
        }
        var optional = F1bTestHelper.Request(setup.Work, $"optional-{Guid.NewGuid():N}@example.test");
        optional.RegistrationInfo = null;
        var accepted = await F1bTestHelper.SubmitAsync(factory, optional, client);
        Assert.StartsWith("CR-", accepted.CaseNumber);
    }

    [Fact]
    public async Task C01_PublicIdempotencyDoesNotDuplicateCaseOrOutbox()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C01 idempotency");
        var request = F1bTestHelper.Request(setup.Work, $"idem-{Guid.NewGuid():N}@example.test");
        var key = $"public-{Guid.NewGuid():N}";
        var first = await F1bTestHelper.SubmitAsync(factory, request, idempotencyKey: key);
        var before = await F1bTestHelper.CountOutboxAsync(factory);
        var second = await F1bTestHelper.SubmitAsync(factory, request, idempotencyKey: key);
        Assert.Equal(first.CaseNumber, second.CaseNumber);
        Assert.Equal(before, await F1bTestHelper.CountOutboxAsync(factory));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.Equal(1, await db.Set<CopyrightCase>().CountAsync(x => x.IdempotencyKey == key));
    }

    [Fact]
    public async Task C02_TargetCapturesPublishedSnapshotAndPartSlugWithoutGuidInput()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C02 snapshot");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work,
            $"snapshot-{Guid.NewGuid():N}@example.test", targetUrl: $"/works/{setup.Work.Work.Slug}/part/{setup.Work.Part.Slug}"));
        var staff = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        var target = Assert.Single(staff.Targets);
        Assert.Equal("part", target.TargetType);
        Assert.Equal(setup.Work.Part.Id, target.WorkPartId);
        Assert.Equal(setup.Work.Part.Id, await TargetIdAsync(target.Id));
        Assert.Equal(setup.Work.Version.Id, target.WorkVersionId);
        Assert.Equal(setup.Work.Work.Slug, target.WorkSlugAtFiling);
        Assert.Equal(64, target.ContentSnapshotHash.Length);
        Assert.Matches("^[0-9a-f]{64}$", target.ContentSnapshotHash);
        using var snapshot = await setup.LegalReviewer.Client.GetAsync($"/api/v1/copyright/case-targets/{target.Id}/snapshot");
        Assert.Equal(HttpStatusCode.OK, snapshot.StatusCode);
        var snapshotJson = await snapshot.Content.ReadFromJsonAsync<JsonElement>(TestJson.Options);
        using var blocks = JsonDocument.Parse(snapshotJson.GetProperty("contentSnapshot").GetString()!);
        Assert.Contains("Текст C02 snapshot", blocks.RootElement[0].GetProperty("text").GetString());
    }

    private async Task<Guid> TargetIdAsync(Guid id)
    {
        using var scope = factory.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<MemorialDbContext>().Set<CaseTarget>().SingleAsync(x => x.Id == id)).TargetId;
    }

    [Fact]
    public async Task C03_OutboxContainsTokensAndViewChecksAuthentication()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C03 tokens");
        var email = $"tokens-{Guid.NewGuid():N}@example.test";
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, email));
        var tokens = await F1bTestHelper.TokensAsync(factory, email);
        using var guest = ApiClient.Create(factory);
        using (var missing = await guest.GetAsync($"/api/v1/public/copyright/cases/{accepted.CaseNumber}/view"))
            Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        using var wrongRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/public/copyright/cases/{accepted.CaseNumber}/view");
        wrongRequest.Headers.Add("X-Case-Access-Token", Convert.ToBase64String(Encoding.UTF8.GetBytes("wrong-token")));
        using (var wrong = await guest.SendAsync(wrongRequest))
            Assert.Equal(HttpStatusCode.Forbidden, wrong.StatusCode);
        var view = await F1bTestHelper.PartyViewAsync(guest, accepted.CaseNumber, tokens.AccessToken);
        Assert.Equal("claimant", view.ViewerRole);
        Assert.Equal(CaseStatus.Received, view.CaseStatus);
    }

    [Fact]
    public async Task C03_ConfirmEmailIsIdempotentAndRejectsWrongToken()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C03 confirm");
        var email = $"confirm-{Guid.NewGuid():N}@example.test";
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, email));
        var tokens = await F1bTestHelper.TokensAsync(factory, email);
        using var guest = ApiClient.Create(factory);
        using (var wrong = await guest.PostAsJsonAsync($"/api/v1/public/copyright/cases/{accepted.CaseNumber}/confirm-email", new { token = "bad" }))
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        for (var i = 0; i < 2; i++)
        {
            using var response = await guest.PostAsJsonAsync($"/api/v1/public/copyright/cases/{accepted.CaseNumber}/confirm-email", new { token = tokens.ConfirmationToken });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True((await response.Content.ReadFromJsonAsync<ConfirmEmailResponse>(TestJson.Options))!.EmailConfirmed);
        }
    }

    [Fact]
    public async Task C04_ContactsAreEncryptedAndOnlyLegalRolesCanDecrypt()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C04 encryption");
        var email = $"private-{Guid.NewGuid():N}@example.test";
        var request = F1bTestHelper.Request(setup.Work, email);
        var accepted = await F1bTestHelper.SubmitAsync(factory, request);
        var staff = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        await using (var connection = new NpgsqlConnection(factory.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                "SELECT encrypted_email, encrypted_phone, encrypted_address FROM case_party WHERE case_id = @id AND role = 'claimant'", connection);
            command.Parameters.AddWithValue("id", staff.Id);
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            for (var i = 0; i < 3; i++) Assert.False(string.IsNullOrWhiteSpace(reader.GetString(i)));
            Assert.DoesNotContain(email, reader.GetString(0), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(request.ClaimantPhone!, reader.GetString(1));
            Assert.DoesNotContain(request.ClaimantAddress!, reader.GetString(2));
        }
        using (var contacts = await setup.LegalReviewer.Client.GetAsync($"/api/v1/copyright/cases/{staff.Id}/contacts"))
        {
            Assert.Equal(HttpStatusCode.OK, contacts.StatusCode);
            var raw = await contacts.Content.ReadAsStringAsync();
            Assert.Contains(email, raw, StringComparison.OrdinalIgnoreCase);
            var contactsJson = await contacts.Content.ReadFromJsonAsync<JsonElement>(TestJson.Options);
            Assert.Equal(request.ClaimantPhone, contactsJson.GetProperty("claimant").GetProperty("phone").GetString());
            Assert.Equal(request.ClaimantAddress, contactsJson.GetProperty("claimant").GetProperty("address").GetString());
        }
        using (var forbidden = await setup.Moderator.Client.GetAsync($"/api/v1/copyright/cases/{staff.Id}/contacts"))
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        var admin = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Admin]);
        using (var contacts = await admin.Client.GetAsync($"/api/v1/copyright/cases/{staff.Id}/contacts"))
            Assert.Equal(HttpStatusCode.OK, contacts.StatusCode);
    }

    [Fact]
    public async Task C04_AuthorAndOutsiderViewRespectOwnershipAndContactPrivacy()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C04 view privacy");
        var email = $"view-private-{Guid.NewGuid():N}@example.test";
        var request = F1bTestHelper.Request(setup.Work, email);
        var accepted = await F1bTestHelper.SubmitAsync(factory, request);
        using var response = await setup.Author.Client.GetAsync($"/api/v1/public/copyright/cases/{accepted.CaseNumber}/view");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(email, raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(request.ClaimantPhone!, raw);
        Assert.DoesNotContain(request.ClaimantAddress!, raw);
        var view = await response.Content.ReadFromJsonAsync<CasePartyViewDto>(TestJson.Options);
        Assert.Equal("author", view!.ViewerRole);
        var outsider = await D1TestHelper.CreateUserAsync(factory);
        using var denied = await outsider.Client.GetAsync($"/api/v1/public/copyright/cases/{accepted.CaseNumber}/view");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task C04_OppositePartyMessagesMaskEmailButOwnMessageKeepsIt()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C04 message mask");
        var email = $"mask-{Guid.NewGuid():N}@example.test";
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, email));
        var tokens = await F1bTestHelper.TokensAsync(factory, email);
        using var claimant = ApiClient.Create(factory);
        const string body = "Мой дополнительный контакт secret-contact@example.test для уточнений";
        using (var response = await claimant.SendWithXsrfAsync(HttpMethod.Post,
                   $"/api/v1/public/copyright/cases/{accepted.CaseNumber}/messages", JsonContent.Create(new { body }),
                   ("X-Case-Access-Token", tokens.AccessToken)))
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var own = await F1bTestHelper.PartyViewAsync(claimant, accepted.CaseNumber, tokens.AccessToken);
        Assert.Contains("secret-contact@example.test", Assert.Single(own.Messages).Body);
        var author = await F1bTestHelper.PartyViewAsync(setup.Author.Client, accepted.CaseNumber);
        Assert.DoesNotContain("secret-contact@example.test", Assert.Single(author.Messages).Body);
        Assert.Contains("[email скрыт]", Assert.Single(author.Messages).Body);
    }

    [Fact]
    public async Task C05_RequestInformationDoesNotCreateViolationOrReputationDelta()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C05 needs info");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"info-{Guid.NewGuid():N}@example.test"));
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        var updated = await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer,
            $"/api/v1/copyright/cases/{item.Id}/workflow",
            new { expectedVersion = 1, action = "requestInformation", note = "Нужна лицензия и источник", missingItems = new[] { "Лицензия" } }, "workflow-info");
        Assert.Equal(CaseStatus.NeedsInformation, updated.CaseStatus);
        Assert.Equal(CaseResolution.None, updated.Resolution);
        using var assessment = await setup.LegalReviewer.Client.GetAsync($"/api/v1/copyright/users/{setup.Author.UserId}/repeat-assessment");
        var repeat = await assessment.Content.ReadFromJsonAsync<RepeatAssessmentDto>(TestJson.Options);
        Assert.Equal(0, repeat!.ConfirmedActiveViolations);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.Equal(0, await db.Set<ConfirmedInfringementRecord>().CountAsync(x => x.CaseId == item.Id));
        Assert.Equal(0, await db.Set<UserReputationLedgerEntry>().CountAsync(x => x.UserId == setup.Author.UserId));
    }

    [Fact]
    public async Task C05_BeginReviewAndRejectKeepProcessAndResolutionSeparate()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C05 review reject");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"reject-{Guid.NewGuid():N}@example.test"));
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        var reviewing = await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/workflow",
            new { expectedVersion = 1, action = "beginReview", note = "Материалы полны" }, "workflow-review");
        Assert.Equal(CaseStatus.InReview, reviewing.CaseStatus);
        using (var empty = await F1bTestHelper.StaffCommandAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/workflow",
                   new { expectedVersion = 2, action = "reject", note = " " }, "workflow-empty-reject"))
            Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        var rejected = await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/workflow",
            new { expectedVersion = 2, action = "reject", note = "Права не подтверждены материалами" }, "workflow-reject");
        Assert.Equal(CaseStatus.Closed, rejected.CaseStatus);
        Assert.Equal(CaseResolution.Rejected, rejected.Resolution);
    }

    [Fact]
    public async Task C05_ModeratorIsForbiddenOnAllLegalStaffRoutes()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C05 moderator");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"mod-{Guid.NewGuid():N}@example.test"));
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        using (var list = await setup.Moderator.Client.GetAsync("/api/v1/copyright/cases"))
            Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        using (var contacts = await setup.Moderator.Client.GetAsync($"/api/v1/copyright/cases/{item.Id}/contacts"))
            Assert.Equal(HttpStatusCode.Forbidden, contacts.StatusCode);
        using var workflow = await F1bTestHelper.StaffCommandAsync(setup.Moderator, $"/api/v1/copyright/cases/{item.Id}/workflow",
            new { expectedVersion = 1, action = "beginReview", note = "Запрещено" }, "moderator-workflow");
        Assert.Equal(HttpStatusCode.Forbidden, workflow.StatusCode);
    }

    [Fact]
    public async Task DeclarationEndpointReturnsCanonicalVersionAndSharingNotice()
    {
        using var client = ApiClient.Create(factory);
        using var response = await client.GetAsync("/api/v1/public/copyright/declaration");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var declaration = await response.Content.ReadFromJsonAsync<CopyrightDeclarationDto>(TestJson.Options);
        Assert.Equal(CopyrightIntakeService.DeclarationVersion, declaration!.Version);
        Assert.Contains("Email", declaration.SharingNotice);
        Assert.Contains("не раскрываются", declaration.SharingNotice);
    }
}
