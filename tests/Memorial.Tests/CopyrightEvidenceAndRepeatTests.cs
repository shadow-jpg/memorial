using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ImageMagick;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Identity.Domain;
using Memorial.Api.Modules.Moderation.Application.Copyright;
using Memorial.Api.Modules.Moderation.Domain.Copyright;
using Memorial.Api.Shared.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class CopyrightEvidenceAndRepeatTests(MediaApiFactory factory) : IClassFixture<MediaApiFactory>
{
    [Fact]
    public async Task C11_ValidPngUploadComputesRealShaAndDownloadsIdenticalBytes()
    {
        var (setup, accepted, tokens) = await SetupCaseAsync("C11 png");
        var bytes = Png();
        using var client = ApiClient.Create(factory);
        using var upload = await UploadAsync(client, accepted.CaseNumber, tokens.AccessToken, bytes, "proof.png", "image/png");
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var evidence = await upload.Content.ReadFromJsonAsync<EvidenceItemDto>(TestJson.Options);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), evidence!.Sha256);
        Assert.Equal("formatChecked", evidence.ScanStatus);
        Assert.Equal("image/png", evidence.ContentType);
        Assert.DoesNotContain("storageKey", await upload.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/copyright/evidence/{evidence.Id}/download");
        request.Headers.Add("X-Case-Access-Token", tokens.AccessToken);
        using var download = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(bytes, await download.Content.ReadAsByteArrayAsync());
        Assert.StartsWith("attachment", download.Content.Headers.ContentDisposition!.ToString());
        Assert.Equal("nosniff", download.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task C11_SvgEvidenceIsRejected()
    {
        var (_, accepted, tokens) = await SetupCaseAsync("C11 svg");
        using var client = ApiClient.Create(factory);
        using var response = await UploadAsync(client, accepted.CaseNumber, tokens.AccessToken,
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>"u8.ToArray(), "evil.svg", "image/svg+xml");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_evidence_format", await F1bTestHelper.ProblemCodeAsync(response));
    }

    [Fact]
    public async Task C11_ExecutableEvidenceIsRejected()
    {
        var (_, accepted, tokens) = await SetupCaseAsync("C11 exe");
        using var client = ApiClient.Create(factory);
        using var response = await UploadAsync(client, accepted.CaseNumber, tokens.AccessToken,
            new byte[] { 0x4d, 0x5a, 0x90, 0, 3, 0, 0, 0 }, "evil.exe", "application/octet-stream");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_evidence_format", await F1bTestHelper.ProblemCodeAsync(response));
    }

    [Fact]
    public async Task C11_TextMasqueradingAsPngIsRejected()
    {
        var (_, accepted, tokens) = await SetupCaseAsync("C11 fake png");
        using var client = ApiClient.Create(factory);
        using var response = await UploadAsync(client, accepted.CaseNumber, tokens.AccessToken,
            Encoding.UTF8.GetBytes("Это не PNG, а обычный текст"), "fake.png", "image/png");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_evidence_format", await F1bTestHelper.ProblemCodeAsync(response));
    }

    [Fact]
    public async Task C11_EvidenceAccessAndStaffShareAreAuthorizedAndIdempotent()
    {
        var (setup, accepted, tokens) = await SetupCaseAsync("C11 share");
        using var claimant = ApiClient.Create(factory);
        using var upload = await UploadAsync(claimant, accepted.CaseNumber, tokens.AccessToken, Png(), "private.png", "image/png");
        var evidence = await upload.Content.ReadFromJsonAsync<EvidenceItemDto>(TestJson.Options);
        using (var authorDenied = await setup.Author.Client.GetAsync($"/api/v1/copyright/evidence/{evidence!.Id}/download"))
            Assert.Equal(HttpStatusCode.Forbidden, authorDenied.StatusCode);
        using (var moderatorDenied = await setup.Moderator.Client.GetAsync($"/api/v1/copyright/evidence/{evidence.Id}/download"))
            Assert.Equal(HttpStatusCode.Forbidden, moderatorDenied.StatusCode);
        var outsider = await D1TestHelper.CreateUserAsync(factory);
        using (var outsiderDenied = await outsider.Client.GetAsync($"/api/v1/copyright/evidence/{evidence.Id}/download"))
            Assert.Equal(HttpStatusCode.Forbidden, outsiderDenied.StatusCode);
        using var guest = ApiClient.Create(factory);
        using (var guestDenied = await guest.GetAsync($"/api/v1/copyright/evidence/{evidence.Id}/download"))
            Assert.Equal(HttpStatusCode.Unauthorized, guestDenied.StatusCode);
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        var beforeEvents = item.Events.Count;
        using (var share = await setup.LegalReviewer.Client.PostAsJsonAsync($"/api/v1/copyright/evidence/{evidence.Id}/share", new { }))
        {
            Assert.Equal(HttpStatusCode.OK, share.StatusCode);
            Assert.True((await share.Content.ReadFromJsonAsync<EvidenceItemDto>(TestJson.Options))!.SharedWithOtherParty);
        }
        var afterFirstShare = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, item.Id);
        Assert.Equal(beforeEvents + 1, afterFirstShare.Events.Count);
        using (var repeat = await setup.LegalReviewer.Client.PostAsJsonAsync($"/api/v1/copyright/evidence/{evidence.Id}/share", new { }))
            Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
        Assert.Equal(afterFirstShare.Events.Count, (await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, item.Id)).Events.Count);
        using (var allowed = await setup.Author.Client.GetAsync($"/api/v1/copyright/evidence/{evidence.Id}/download"))
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        var view = await F1bTestHelper.PartyViewAsync(setup.Author.Client, accepted.CaseNumber);
        Assert.Contains(view.Evidence, x => x.Id == evidence.Id);
    }

    [Fact]
    public async Task C12_ThreeConfirmedCasesRecommendHumanReviewWithoutAutoBan()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C12 repeat three");
        for (var index = 0; index < 3; index++)
        {
            var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"repeat-{index}-{Guid.NewGuid():N}@example.test"));
            var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
            await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/confirm-infringement",
                new { expectedVersion = 1, reason = $"Подтверждённое нарушение {index + 1}" }, $"repeat-confirm-{index}");
        }
        using var assessment = await setup.LegalReviewer.Client.GetAsync($"/api/v1/copyright/users/{setup.Author.UserId}/repeat-assessment");
        var repeat = await assessment.Content.ReadFromJsonAsync<RepeatAssessmentDto>(TestJson.Options);
        Assert.Equal(3, repeat!.ConfirmedActiveViolations);
        Assert.Equal("temporaryRestrictionReview", repeat.SuggestedStep);
        Assert.True(repeat.RequiresHumanDecision);
        Assert.False(repeat.AutoBanApplied);
        using (var scope = factory.Services.CreateScope())
        {
            var user = await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(setup.Author.UserId.ToString());
            Assert.Null(user!.LockoutEnd);
        }
        using var loginClient = ApiClient.Create(factory);
        using var login = await loginClient.PostAsJsonAsync("/api/v1/auth/login", new { email = setup.Author.Email, password = TestAccount.Password, rememberMe = false });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task C12_RejectedAndIncompleteCasesDoNotAffectRepeatAssessment()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C12 no strikes");
        for (var index = 0; index < 2; index++)
        {
            var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"no-strike-{index}-{Guid.NewGuid():N}@example.test"));
            var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
            await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/workflow",
                new { expectedVersion = 1, action = index == 0 ? "requestInformation" : "reject", note = "Недостаточно подтверждающих материалов" }, $"no-strike-{index}");
        }
        using var response = await setup.LegalReviewer.Client.GetAsync($"/api/v1/copyright/users/{setup.Author.UserId}/repeat-assessment");
        Assert.Equal(0, (await response.Content.ReadFromJsonAsync<RepeatAssessmentDto>(TestJson.Options))!.ConfirmedActiveViolations);
    }

    [Fact]
    public async Task C12_TwoAbuseFlagsCauseEnhancedReviewButNotRejectionAndNormalizeEmailCase()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "C12 abuse");
        var normalized = $"owner-{Guid.NewGuid():N}@example.test";
        for (var index = 0; index < 2; index++)
        {
            var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, normalized));
            var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
            await F1bTestHelper.CommandDtoAsync(setup.LegalReviewer, $"/api/v1/copyright/cases/{item.Id}/claimant-abuse-flag",
                new { expectedVersion = 1, flag = true, reason = "Повторные необоснованные массовые жалобы" }, $"abuse-flag-{index}");
        }
        var third = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, normalized.ToUpperInvariant()));
        Assert.Equal("received", third.Status);
        var thirdItem = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, third.CaseNumber);
        Assert.True(thirdItem.RequiresEnhancedReview);
        Assert.Equal(CaseStatus.VerificationPending, thirdItem.CaseStatus);
        using var scope = factory.Services.CreateScope();
        var outbox = scope.ServiceProvider.GetRequiredService<MemorialDbContext>().Set<Memorial.Api.Modules.Moderation.Domain.NotificationOutboxMessage>();
        Assert.Contains(await outbox.ToListAsync(), x => x.TemplateKind == "copyright-case-received" && x.PlainTextBody.Contains(third.CaseNumber));
    }

    [Fact]
    public void LookupHashNormalizesEmailCaseAndWhitespace()
    {
        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ILookupHashService>();
        Assert.Equal(service.ComputeEmailHash(" Test@Example.com "), service.ComputeEmailHash("test@example.com"));
        Assert.NotEqual(service.ComputeEmailHash("other@example.com"), service.ComputeEmailHash("test@example.com"));
        Assert.Equal(64, service.ComputeEmailHash("test@example.com").Length);
    }

    [Fact]
    public async Task StaffCaseListAcceptsCamelCaseStatusAndRejectsUnknownFilter()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "Staff list filter");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"list-{Guid.NewGuid():N}@example.test"));
        using (var response = await setup.LegalReviewer.Client.GetAsync("/api/v1/copyright/cases?status=received&pageSize=20"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var list = await response.Content.ReadFromJsonAsync<CopyrightCaseListDto>(TestJson.Options);
            Assert.Contains(list!.Items, x => x.CaseNumber == accepted.CaseNumber && x.PriorityTier == "standard");
        }
        using var invalid = await setup.LegalReviewer.Client.GetAsync("/api/v1/copyright/cases?status=notAStatus");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task StaffMessageDoesNotRequireCommandVersionAndQueuesSafeNotification()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "Staff message");
        var email = $"staff-message-{Guid.NewGuid():N}@example.test";
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, email));
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        using var response = await setup.LegalReviewer.Client.PostAsJsonAsync($"/api/v1/copyright/cases/{item.Id}/messages",
            new { body = "Нужно уточнить лицензию" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var message = await response.Content.ReadFromJsonAsync<CaseMessageItemDto>(TestJson.Options);
        Assert.Equal("staff", message!.Side);
        Assert.Equal(1, (await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, item.Id)).Version);
        using var scope = factory.Services.CreateScope();
        var pending = await scope.ServiceProvider.GetRequiredService<MemorialDbContext>().Set<Memorial.Api.Modules.Moderation.Domain.NotificationOutboxMessage>()
            .SingleAsync(x => x.IdempotencyKey == $"case-msg:{message.Id}");
        Assert.DoesNotContain("Нужно уточнить лицензию", pending.PlainTextBody);
    }

    [Fact]
    public async Task StaffCanReadSnapshotButModeratorCannot()
    {
        var setup = await F1bTestHelper.SetupAsync(factory, "Snapshot role");
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, $"snapshot-role-{Guid.NewGuid():N}@example.test"));
        var item = await F1bTestHelper.StaffCaseAsync(setup.LegalReviewer, accepted.CaseNumber);
        var targetId = item.Targets.Single().Id;
        using (var response = await setup.LegalReviewer.Client.GetAsync($"/api/v1/copyright/case-targets/{targetId}/snapshot"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl!.Private);
            Assert.True(response.Headers.CacheControl.NoStore);
        }
        using var denied = await setup.Moderator.Client.GetAsync($"/api/v1/copyright/case-targets/{targetId}/snapshot");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    private async Task<(F1bSetup Setup, CopyrightCaseAcceptedDto Accepted, (string AccessToken, string ConfirmationToken) Tokens)> SetupCaseAsync(string title)
    {
        var setup = await F1bTestHelper.SetupAsync(factory, title);
        var email = $"evidence-{Guid.NewGuid():N}@example.test";
        var accepted = await F1bTestHelper.SubmitAsync(factory, F1bTestHelper.Request(setup.Work, email));
        var tokens = await F1bTestHelper.TokensAsync(factory, email);
        return (setup, accepted, tokens);
    }

    private static Task<HttpResponseMessage> UploadAsync(
        ApiClient client,
        string caseNumber,
        string accessToken,
        byte[] bytes,
        string fileName,
        string contentType)
    {
        var form = new MultipartFormDataContent();
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        form.Add(content, "file", fileName);
        return client.SendWithXsrfAsync(HttpMethod.Post, $"/api/v1/public/copyright/cases/{caseNumber}/evidence",
            form, ("X-Case-Access-Token", accessToken));
    }

    private static byte[] Png()
    {
        using var image = new MagickImage(MagickColors.Red, 10, 10);
        return image.ToByteArray(MagickFormat.Png);
    }
}
