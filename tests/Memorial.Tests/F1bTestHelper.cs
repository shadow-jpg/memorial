using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Moderation.Application;
using Memorial.Api.Modules.Moderation.Application.Copyright;
using Memorial.Api.Shared.Email;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed record F1bSetup(
    E1Work Work,
    TestAccount Author,
    TestAccount Moderator,
    TestAccount LegalReviewer);

public static class F1bTestHelper
{
    public const string Objection = "Я подтверждаю свои права на опубликованный материал и возражаю против ограничения.";

    public static async Task<F1bSetup> SetupAsync(MediaApiFactory factory, string title)
    {
        var author = await D1TestHelper.CreateUserAsync(factory);
        var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var legal = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.LegalReviewer, MemorialRoles.Admin]);
        var work = await E1TestHelper.CreatePublishedWorkAsync(factory, author, moderator, title);
        return new F1bSetup(work, author, moderator, legal);
    }

    public static CreateCopyrightCaseRequest Request(
        E1Work work,
        string email,
        string jurisdiction = "dmca",
        string? targetUrl = null)
    {
        return new CreateCopyrightCaseRequest
        {
            ClaimantPublicName = "Заявитель Тестовый",
            ClaimantEmail = email,
            ClaimantPhone = "+375-29-555-01-02",
            ClaimantAddress = "Приватный адрес заявителя, дом 17",
            ClaimedWorkTitle = "Оригинальное произведение",
            ClaimedWorkAuthor = "Автор оригинала",
            FirstPublicationSource = "Библиографический источник оригинала",
            RightsBasis = "Авторские права принадлежат заявителю на основании создания оригинала",
            Targets = [new CreateCaseTargetRequest { Url = targetUrl ?? $"/works/{work.Work.Slug}" }],
            DeclarationVersion = CopyrightIntakeService.DeclarationVersion,
            DeclarationSignature = "Заявитель",
            GoodFaithConfirmed = true,
            AuthorityConfirmed = true,
            SharingSummaryConfirmed = true,
            JurisdictionProfile = jurisdiction
        };
    }

    public static async Task<CopyrightCaseAcceptedDto> SubmitAsync(
        MediaApiFactory factory,
        CreateCopyrightCaseRequest request,
        ApiClient? client = null,
        string? idempotencyKey = null)
    {
        var ownsClient = client is null;
        client ??= ApiClient.Create(factory);
        try
        {
            var headers = idempotencyKey is null ? [] : new[] { ("Idempotency-Key", idempotencyKey) };
            using var response = await client.SendWithXsrfAsync(HttpMethod.Post,
                "/api/v1/public/copyright/cases", JsonContent.Create(request), headers);
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<CopyrightCaseAcceptedDto>(TestJson.Options))!;
        }
        finally
        {
            if (ownsClient) client.Dispose();
        }
    }

    public static Task<HttpResponseMessage> StaffCommandAsync<T>(
        TestAccount staff,
        string url,
        T body,
        string? key = null) =>
        staff.Client.SendWithXsrfAsync(HttpMethod.Post, url, JsonContent.Create(body),
            key is null ? [] : [("Idempotency-Key", key)]);

    public static async Task<CopyrightCaseStaffDto> StaffCaseAsync(TestAccount staff, Guid caseId)
    {
        using var response = await staff.Client.GetAsync($"/api/v1/copyright/cases/{caseId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CopyrightCaseStaffDto>(TestJson.Options))!;
    }

    public static async Task<CopyrightCaseStaffDto> StaffCaseAsync(TestAccount staff, string caseNumber)
    {
        using var response = await staff.Client.GetAsync($"/api/v1/copyright/cases/by-number/{caseNumber}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CopyrightCaseStaffDto>(TestJson.Options))!;
    }

    public static async Task<CopyrightCaseStaffDto> CommandDtoAsync<T>(
        TestAccount staff,
        string url,
        T body,
        string key)
    {
        using var response = await StaffCommandAsync(staff, url, body, key);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CopyrightCaseStaffDto>(TestJson.Options))!;
    }

    public static async Task DeliverAsync(MediaApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<INotificationOutboxProcessor>().ProcessPendingAsync(100);
    }

    public static async Task<(string AccessToken, string ConfirmationToken)> TokensAsync(
        MediaApiFactory factory,
        string email)
    {
        await DeliverAsync(factory);
        using var scope = factory.Services.CreateScope();
        var letters = scope.ServiceProvider.GetRequiredService<ICapturedEmailStore>().GetEmails(email);
        var letter = letters.FirstOrDefault(x => x.TextBody.Contains("accessToken=", StringComparison.Ordinal));
        Assert.NotNull(letter);
        var access = Regex.Match(letter.TextBody, @"[?&]accessToken=([^&\s]+)").Groups[1].Value;
        var confirmation = Regex.Match(letter.TextBody, @"[?&]confirmToken=([^&\s]+)").Groups[1].Value;
        Assert.False(string.IsNullOrWhiteSpace(access));
        Assert.False(string.IsNullOrWhiteSpace(confirmation));
        return (Uri.UnescapeDataString(access), Uri.UnescapeDataString(confirmation));
    }

    public static async Task<CasePartyViewDto> PartyViewAsync(
        ApiClient client,
        string caseNumber,
        string? accessToken = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/public/copyright/cases/{caseNumber}/view");
        if (accessToken is not null) request.Headers.Add("X-Case-Access-Token", accessToken);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CasePartyViewDto>(TestJson.Options))!;
    }

    public static object Restriction(int version, string mode = "temporaryDisable", string? targetId = null) => new
    {
        expectedVersion = version,
        mode,
        reasonText = "Ограничение для проверки основания жалобы",
        reasonCode = "rights-claim",
        territory = mode == "legalHold" ? "RU" : null,
        legalBasis = mode == "legalHold" ? "Судебное удержание по материалам дела" : null,
        reviewBy = mode == "legalHold" ? DateTimeOffset.UtcNow.AddDays(2).ToString("O") : null,
        caseTargetId = targetId
    };

    public static async Task<int> CountOutboxAsync(MediaApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        return await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(
            scope.ServiceProvider.GetRequiredService<MemorialDbContext>().Set<Memorial.Api.Modules.Moderation.Domain.NotificationOutboxMessage>());
    }

    public static async Task<string> ProblemCodeAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("code").GetString()!;
    }
}
