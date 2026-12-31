using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Moderation.Domain.Copyright;
using Memorial.Api.Modules.Publishing.Application;
using Memorial.Api.Modules.Recommendations.Application;
using Memorial.Api.Modules.Recommendations.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class RecommendationTests(MemorialApiFactory factory) : IClassFixture<MemorialApiFactory>
{
    [Fact]
    public async Task GuestColdStartReturnsVisibleExplainedCards()
    {
        using var guest = ApiClient.Create(factory);
        using var response = await guest.GetAsync("/api/v1/recommendations/for-you");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var feed = await response.Content.ReadFromJsonAsync<RecommendationFeedDto>(TestJson.Options);
        Assert.NotNull(feed);
        Assert.False(feed.IsPersonalized);
        Assert.NotNull(feed.ColdStartReason);
        Assert.True(feed.Items.Count >= 3);
        string[] allowed = ["editorial", "sharedTag", "sameGenre", "authorFollowed", "personalizedTag", "coldStart"];
        Assert.All(feed.Items, item =>
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Work.Slug));
            Assert.False(string.IsNullOrWhiteSpace(item.Work.Title));
            Assert.False(string.IsNullOrWhiteSpace(item.Reason));
            Assert.Contains(item.ReasonCode, allowed);
            Assert.NotNull(item.MatchedTags);
        });
        Assert.DoesNotContain(feed.Items, item => item.Work.Slug is "hidden-draft-sample" or "hidden-softdeleted-sample");
    }

    [Fact]
    public async Task AuthorizedColdStartUsesPrivateNoStoreAndClampsLimit()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        using var response = await reader.Client.GetAsync("/api/v1/recommendations/for-you?limit=0");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("private", response.Headers.CacheControl?.ToString());
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        var feed = await response.Content.ReadFromJsonAsync<RecommendationFeedDto>(TestJson.Options);
        Assert.False(feed!.IsPersonalized);
        Assert.Single(feed.Items);
    }

    [Fact]
    public async Task LibraryTagProducesPersonalizedExplanation()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var source = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, tags: ["редкая-тема-g1"]);
        var target = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, tags: ["редкая-тема-g1", "другое"]);
        await F1TestHelper.AddToLibraryAsync(reader, source.WorkId);
        var feed = await G1TestHelper.ForYouAsync(reader.Client);
        var item = Assert.Single(feed.Items, item => item.Work.Id == target.WorkId);
        Assert.True(feed.IsPersonalized);
        Assert.Equal("personalizedTag", item.ReasonCode);
        Assert.Contains("редкая-тема-g1", item.MatchedTags);
        Assert.Contains("редкая-тема-g1", item.Reason);
    }

    [Fact]
    public async Task SubscriptionProducesAuthorExplanationWhenTagsDoNotMatch()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var source = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, tags: ["исходный-тег"]);
        var target = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, tags: ["другой-тег"]);
        using var subscription = await reader.Client.PutAsJsonAsync(
            $"/api/v1/library/subscriptions/{source.AuthorId}", new { subscribed = true });
        Assert.Equal(HttpStatusCode.OK, subscription.StatusCode);
        var feed = await G1TestHelper.ForYouAsync(reader.Client);
        var item = Assert.Single(feed.Items, item => item.Work.Id == target.WorkId);
        Assert.Equal("authorFollowed", item.ReasonCode);
        Assert.Empty(item.MatchedTags);
    }

    [Fact]
    public async Task SimilarUsesSharedTagAndRejectsMissingSource()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        var source = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, tags: ["совпадающая-тема"]);
        var target = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, tags: ["совпадающая-тема"]);
        using var guest = ApiClient.Create(factory);
        using var response = await guest.GetAsync($"/api/v1/recommendations/works/{source.WorkId}?limit=20");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var feed = await response.Content.ReadFromJsonAsync<RecommendationFeedDto>(TestJson.Options);
        Assert.DoesNotContain(feed!.Items, item => item.Work.Id == source.WorkId);
        var item = Assert.Single(feed.Items, item => item.Work.Id == target.WorkId);
        Assert.Equal("sharedTag", item.ReasonCode);
        Assert.Contains("совпадающая-тема", item.MatchedTags);
        Assert.Contains("совпадающая-тема", item.Reason);
        Assert.Equal(HttpStatusCode.NotFound,
            (await guest.GetAsync($"/api/v1/recommendations/works/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task NotInterestedIsIdempotentUserSpecificAndRemovable()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        using var other = await D1TestHelper.CreateUserAsync(factory);
        var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner);
        for (var index = 0; index < 3; index++)
        {
            using var response = await reader.Client.PutAsJsonAsync(
                $"/api/v1/recommendations/works/{work.WorkId}/feedback", new { feedback = "notInterested" });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            Assert.Equal(1, await db.Set<UserWorkFeedback>().CountAsync(item =>
                item.UserId == reader.UserId && item.WorkId == work.WorkId));
        }

        Assert.DoesNotContain((await G1TestHelper.ForYouAsync(reader.Client)).Items,
            item => item.Work.Id == work.WorkId);
        Assert.Contains((await G1TestHelper.ForYouAsync(other.Client)).Items,
            item => item.Work.Id == work.WorkId);
        using var listResponse = await reader.Client.GetAsync("/api/v1/recommendations/not-interested");
        var list = await listResponse.Content.ReadFromJsonAsync<NotInterestedResponse>(TestJson.Options);
        var listed = Assert.Single(list!.Items, item => item.WorkId == work.WorkId);
        Assert.NotNull(listed.Work);
        using var removed = await reader.Client.PutAsJsonAsync(
            $"/api/v1/recommendations/works/{work.WorkId}/feedback", new { feedback = (string?)null });
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        var removedDto = await removed.Content.ReadFromJsonAsync<UserWorkFeedbackDto>(TestJson.Options);
        Assert.Null(removedDto!.Feedback);
        Assert.Contains((await G1TestHelper.ForYouAsync(reader.Client)).Items,
            item => item.Work.Id == work.WorkId);
        using var emptyResponse = await reader.Client.GetAsync("/api/v1/recommendations/not-interested");
        var empty = await emptyResponse.Content.ReadFromJsonAsync<NotInterestedResponse>(TestJson.Options);
        Assert.DoesNotContain(empty!.Items, item => item.WorkId == work.WorkId);
    }

    [Fact]
    public async Task FeedbackValidatesValueAuthenticationAndVisibility()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        using var guest = ApiClient.Create(factory);
        var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner);
        using var invalid = await reader.Client.PutAsJsonAsync(
            $"/api/v1/recommendations/works/{work.WorkId}/feedback", new { feedback = "somethingElse" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal("invalid_feedback_value", await D1TestHelper.ProblemCodeAsync(invalid));
        using var anonymous = await guest.PutAsJsonAsync(
            $"/api/v1/recommendations/works/{work.WorkId}/feedback", new { feedback = "notInterested" });
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        using var deleted = await owner.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{work.WorkId}/soft-delete", new { reason = "Скрыть для G1" });
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        using var hidden = await reader.Client.PutAsJsonAsync(
            $"/api/v1/recommendations/works/{work.WorkId}/feedback", new { feedback = "notInterested" });
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
    }

    [Fact]
    public async Task MoratoriumExcludesWorkAndLiftRestoresWithoutHistoryPenalty()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, tags: ["мораторий-g1"]);
        var other = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, tags: ["мораторий-g1"]);
        Assert.Contains((await G1TestHelper.ForYouAsync(ApiClient.Create(factory))).Items,
            item => item.Work.Id == work.WorkId);
        using var created = await F1TestHelper.CreateMoratoriumAsync(moderator, "work", work.WorkId, 48);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var createdJson = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var moratoriumId = createdJson.RootElement.GetProperty("id").GetGuid();
        Assert.DoesNotContain((await G1TestHelper.ForYouAsync(ApiClient.Create(factory))).Items,
            item => item.Work.Id == work.WorkId);
        using var guest = ApiClient.Create(factory);
        using var similar = await guest.GetAsync($"/api/v1/recommendations/works/{other.WorkId}?limit=30");
        var similarFeed = await similar.Content.ReadFromJsonAsync<RecommendationFeedDto>(TestJson.Options);
        Assert.DoesNotContain(similarFeed!.Items, item => item.Work.Id == work.WorkId);
        Assert.Equal(HttpStatusCode.NotFound,
            (await guest.GetAsync($"/api/v1/recommendations/works/{work.WorkId}")).StatusCode);
        using var lifted = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/moratoriums/{moratoriumId}/lift", new { reason = "Ошибочное решение отменено" });
        Assert.Equal(HttpStatusCode.OK, lifted.StatusCode);
        Assert.Contains((await G1TestHelper.ForYouAsync(ApiClient.Create(factory))).Items,
            item => item.Work.Id == work.WorkId);
    }

    [Fact]
    public async Task LegalHoldExcludesWorkFromBothRecommendationFeeds()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner);
        var other = await G1TestHelper.CreatePublishedWorkAsync(factory, owner);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            var caseId = Guid.NewGuid();
            var now = DateTimeOffset.UtcNow;
            db.Add(new CopyrightCase
            {
                Id = caseId,
                PublicCaseNumber = caseId.ToString("N"),
                CreatedAt = now,
                UpdatedAt = now,
                EmailConfirmationExpiresAt = now.AddDays(1)
            });
            db.Add(new LegalHold
            {
                Id = Guid.NewGuid(),
                CaseId = caseId,
                TargetType = "work",
                TargetId = work.WorkId,
                WorkId = work.WorkId,
                Basis = "Проверка единой видимости G1",
                Territory = "all",
                ReviewBy = now.AddDays(30),
                StartsAt = now,
                CreatedBy = owner.UserId
            });
            await db.SaveChangesAsync();
        }

        Assert.DoesNotContain((await G1TestHelper.ForYouAsync(ApiClient.Create(factory))).Items,
            item => item.Work.Id == work.WorkId);
        using var guest = ApiClient.Create(factory);
        using var response = await guest.GetAsync($"/api/v1/recommendations/works/{other.WorkId}?limit=30");
        var feed = await response.Content.ReadFromJsonAsync<RecommendationFeedDto>(TestJson.Options);
        Assert.DoesNotContain(feed!.Items, item => item.Work.Id == work.WorkId);
    }

    [Fact]
    public async Task HardDeleteCascadesFeedbackAndEditorialPick()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            db.Add(new EditorialPick
            {
                Id = Guid.NewGuid(),
                WorkId = work.WorkId,
                ShelfKey = "g1-hard-delete",
                Priority = 1,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        using var feedback = await reader.Client.PutAsJsonAsync(
            $"/api/v1/recommendations/works/{work.WorkId}/feedback", new { feedback = "notInterested" });
        Assert.Equal(HttpStatusCode.OK, feedback.StatusCode);
        using var previewResponse = await owner.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{work.WorkId}/deletion-preview", new { mode = "hard" });
        Assert.Equal(HttpStatusCode.OK, previewResponse.StatusCode);
        var preview = await previewResponse.Content.ReadFromJsonAsync<DeletionPreviewDto>(TestJson.Options);
        using var deleted = await owner.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{work.WorkId}/hard-delete", new
            {
                confirmationToken = preview!.ConfirmationToken,
                exactTitle = work.Title,
                password = TestAccount.Password
            });
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            Assert.False(await db.Set<UserWorkFeedback>().AnyAsync(item => item.WorkId == work.WorkId));
            Assert.False(await db.Set<EditorialPick>().AnyAsync(item => item.WorkId == work.WorkId));
        }

        using var list = await reader.Client.GetAsync("/api/v1/recommendations/not-interested");
        var payload = await list.Content.ReadFromJsonAsync<NotInterestedResponse>(TestJson.Options);
        Assert.DoesNotContain(payload!.Items, item => item.WorkId == work.WorkId);
    }

    [Fact]
    public async Task HiddenNotInterestedWorkHasNullSummary()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner);
        await reader.Client.PutAsJsonAsync($"/api/v1/recommendations/works/{work.WorkId}/feedback",
            new { feedback = "notInterested" });
        await owner.Client.PostAsJsonAsync($"/api/v1/studio/works/{work.WorkId}/soft-delete",
            new { reason = "Скрыть карточку" });
        using var response = await reader.Client.GetAsync("/api/v1/recommendations/not-interested");
        var payload = await response.Content.ReadFromJsonAsync<NotInterestedResponse>(TestJson.Options);
        var item = Assert.Single(payload!.Items, item => item.WorkId == work.WorkId);
        Assert.Null(item.Work);
        Assert.DoesNotContain(work.Title, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task PaidRecommendationsContainMetadataButNoFullText()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        var paid = await G1TestHelper.CreatePublishedWorkAsync(factory, owner,
            tags: ["платная-g1"], accessModel: AccessModel.Paid);
        var other = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, tags: ["платная-g1"]);
        using var guest = ApiClient.Create(factory);
        using var response = await guest.GetAsync($"/api/v1/recommendations/works/{other.WorkId}?limit=30");
        var raw = await response.Content.ReadAsStringAsync();
        Assert.Contains(paid.WorkId.ToString(), raw);
        Assert.DoesNotContain("Текстовый блок G1 1", raw);
        var feed = JsonSerializer.Deserialize<RecommendationFeedDto>(raw, TestJson.Options);
        Assert.Equal(AccessModel.Paid, Assert.Single(feed!.Items, item => item.Work.Id == paid.WorkId).Work.AccessModel);
    }

    [Fact]
    public async Task EarnedAchievementDoesNotChangeRecommendationOrder()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner);
        var before = await G1TestHelper.ForYouAsync(reader.Client);
        await G1TestHelper.AddHourAsync(reader, work);
        Assert.True((await G1TestHelper.AchievementAsync(reader, "Первый тихий час")).Earned);
        var after = await G1TestHelper.ForYouAsync(reader.Client);
        Assert.Equal(before.Items.Select(item => item.Work.Id), after.Items.Select(item => item.Work.Id));
        Assert.Equal(before.Items.Select(item => item.ReasonCode), after.Items.Select(item => item.ReasonCode));
    }
}
