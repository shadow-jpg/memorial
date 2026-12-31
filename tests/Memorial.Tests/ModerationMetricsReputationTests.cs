using System.Net;
using System.Net.Http.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Moderation.Application;
using Memorial.Api.Modules.Moderation.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class ModerationMetricsReputationTests(MediaApiFactory factory) : IClassFixture<MediaApiFactory>
{
    [Fact]
    public void MedianAndNearestRankP95AreDeterministic()
    {
        Assert.Equal((2.5, 4), ModerationStats.ComputeMedianAndP95([1, 2, 3, 4]));
        Assert.Equal((10, 10), ModerationStats.ComputeMedianAndP95([10]));
        Assert.Equal((3, 5), ModerationStats.ComputeMedianAndP95([5, 1, 4, 2, 3]));
    }

    [Fact]
    public async Task MetricsRequireStaffAndExposeConsistentQueue()
    {
        using var guest = ApiClient.Create(factory);
        using var guestResponse = await guest.GetAsync("/api/v1/moderation/metrics");
        Assert.Equal(HttpStatusCode.Unauthorized, guestResponse.StatusCode);
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var authorResponse = await author.Client.GetAsync("/api/v1/moderation/metrics");
        Assert.Equal(HttpStatusCode.Forbidden, authorResponse.StatusCode);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        using var response = await moderator.Client.GetAsync("/api/v1/moderation/metrics");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = await response.Content.ReadFromJsonAsync<ModerationMetricsDto>(TestJson.Options);
        Assert.NotNull(dto);
        Assert.False(string.IsNullOrWhiteSpace(dto.Note));
        Assert.Equal(dto.PendingSubmissionsCount + dto.PendingMemoryBookCount + dto.PendingAppealsCount,
            dto.QueueSize);
    }

    [Fact]
    public async Task MetricsIncludeRealSubmissionDecisionSample()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        await F1TestHelper.PublishedAsync(factory, author, moderator, "Метрика первого решения F1");
        using var response = await moderator.Client.GetAsync("/api/v1/moderation/metrics");
        var dto = await response.Content.ReadFromJsonAsync<ModerationMetricsDto>(TestJson.Options);
        Assert.True(dto!.SampleSizeDecisions >= 1);
        Assert.NotNull(dto.MedianFirstDecisionHours);
        Assert.NotNull(dto.P95FirstDecisionHours);
        Assert.True(dto.MedianFirstDecisionHours >= 0);
    }

    [Fact]
    public async Task ReputationIsPrivateAndAbsentFromPublicWorkJson()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        using var guest = ApiClient.Create(factory);
        using var guestResponse = await guest.GetAsync($"/api/v1/moderation/reputation/{author.UserId}");
        using var authorResponse = await author.Client.GetAsync($"/api/v1/moderation/reputation/{author.UserId}");
        Assert.Equal(HttpStatusCode.Unauthorized, guestResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, authorResponse.StatusCode);
        using var staffResponse = await moderator.Client.GetAsync($"/api/v1/moderation/reputation/{author.UserId}");
        Assert.Equal(HttpStatusCode.OK, staffResponse.StatusCode);
        var reputation = await staffResponse.Content.ReadFromJsonAsync<UserReputationDto>(TestJson.Options);
        Assert.Equal(0, reputation!.ConfirmedViolations);
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, "Публичность репутации F1");
        var publicJson = await guest.GetStringAsync($"/api/v1/public/works/{published.Work.Slug}");
        Assert.DoesNotContain("reputation", publicJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("confirmedViolations", publicJson);
    }

    [Fact]
    public async Task AcceptedAppealReversesMoratoriumLedgerIdempotently()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var published = await F1TestHelper.PublishedAsync(factory, author, moderator, "Ledger апелляции F1");
        using var createdResponse = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", published.Work.Id);
        var moratorium = await createdResponse.Content.ReadFromJsonAsync<MoratoriumDto>(TestJson.Options);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            db.Add(new UserReputationLedgerEntry
            {
                Id = Guid.NewGuid(),
                UserId = author.UserId,
                SourceKind = "moratorium",
                SourceRecordId = moratorium!.Id,
                Delta = 1,
                Reason = "Тестовая связанная запись",
                CreatedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }
        using var appealed = await author.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratoriums/{moratorium!.Id}/appeal", new { text = "Прошу отменить ошибочное решение" });
        using var appealJson = System.Text.Json.JsonDocument.Parse(await appealed.Content.ReadAsStringAsync());
        var appealId = appealJson.RootElement.GetProperty("appealId").GetGuid();
        using var resolved = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratorium-appeals/{appealId}/resolve",
            new { decision = "accepted", note = "Подтверждена ошибка" });
        Assert.Equal(HttpStatusCode.OK, resolved.StatusCode);
        using var repeated = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratorium-appeals/{appealId}/resolve",
            new { decision = "accepted", note = "Повторная отмена" });
        Assert.Equal(HttpStatusCode.Conflict, repeated.StatusCode);
        using var response = await moderator.Client.GetAsync($"/api/v1/moderation/reputation/{author.UserId}");
        var reputation = await response.Content.ReadFromJsonAsync<UserReputationDto>(TestJson.Options);
        Assert.Equal(0, reputation!.ConfirmedViolations);
        Assert.Equal(1, reputation.OverturnedDecisions);
        Assert.Equal(1, reputation.AppealsDecided);
    }
}

public sealed class EmptyModerationMetricsTests(MediaApiFactory factory) : IClassFixture<MediaApiFactory>
{
    [Fact]
    public async Task EmptyDecisionAndAppealSamplesReturnNullPercentilesAndRate()
    {
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        using var response = await moderator.Client.GetAsync("/api/v1/moderation/metrics");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = await response.Content.ReadFromJsonAsync<ModerationMetricsDto>(TestJson.Options);
        Assert.Equal(0, dto!.SampleSizeDecisions);
        Assert.Equal(0, dto.SampleSizeAppeals);
        Assert.Null(dto.MedianFirstDecisionHours);
        Assert.Null(dto.P95FirstDecisionHours);
        Assert.Null(dto.AppealOverturnRate);
    }
}
