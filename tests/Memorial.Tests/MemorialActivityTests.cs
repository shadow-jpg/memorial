using System.Net;
using System.Net.Http.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Archive.Domain;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Gamification.Application;
using Memorial.Api.Modules.Gamification.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class MemorialActivityTests(MemorialApiFactory factory) : IClassFixture<MemorialApiFactory>
{
    [Fact]
    public async Task ActivityRequiresAuthenticationAndBoundedNonemptyBatch()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        using var guest = ApiClient.Create(factory);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await Activity(guest, Event("chronologyOpened", Guid.NewGuid()))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await reader.Client.PostAsJsonAsync("/api/v1/gamification/memorial/activity",
                new { events = Array.Empty<object>() })).StatusCode);
        var tooMany = Enumerable.Range(0, 51).Select(_ => Event("unknown", "x")).ToArray();
        using var response = await Activity(reader, tooMany);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_memorial_activity_batch", await D1TestHelper.ProblemCodeAsync(response));
    }

    [Fact]
    public async Task ChronologyAcceptsFiveRealEventsAndDeduplicatesGuidFormsAndRejectsFakeIds()
    {
        var ids = await ChronologyIds(5);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var events = ids.Select(id => Event("chronologyOpened", id)).ToList();
        events.Add(Event("chronologyOpened", ids[0]));
        events.Add(Event("chronologyOpened", ids[0].ToString("N").ToUpperInvariant()));
        events.Add(Event("chronologyOpened", ids[0].ToString("D").ToUpperInvariant()));
        using var response = await Activity(reader, events.ToArray());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<MemorialActivityResultDto>(TestJson.Options);
        Assert.Equal(5, result!.AcceptedCount);
        Assert.Equal(3, result.DuplicateOrInvalidCount);
        Assert.Equal(5, result.ChronologyEventsOpened);
        Assert.True((await G1TestHelper.AchievementAsync(reader, "Пять страниц жизни")).Earned);
        using var other = await D1TestHelper.CreateUserAsync(factory);
        var partial = ids.Take(3).Select(id => Event("chronologyOpened", id))
            .Concat([Event("chronologyOpened", Guid.NewGuid()), Event("chronologyOpened", "fake")]).ToArray();
        var partialResult = await Result(other, partial);
        Assert.Equal(3, partialResult.AcceptedCount);
        Assert.Equal(2, partialResult.DuplicateOrInvalidCount);
        Assert.Equal(3, partialResult.ChronologyEventsOpened);
        Assert.False((await G1TestHelper.AchievementAsync(other, "Пять страниц жизни")).Earned);
    }

    [Fact]
    public async Task ThreeMemorialCardsUnlockArchiveReaderButRepeatsAndFakeSourcesDoNot()
    {
        var workIds = await MemorialWorkIds();
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var result = await Result(reader, workIds.Select(id => Event("sourceOpened", id)).ToArray());
        Assert.Equal(3, result.AcceptedCount);
        Assert.Equal(3, result.ArchiveSourcesOpened);
        Assert.True((await G1TestHelper.AchievementAsync(reader, "Читатель архива")).Earned);
        using var other = await D1TestHelper.CreateUserAsync(factory);
        var repeated = Enumerable.Range(0, 5).Select(_ => Event("sourceOpened", workIds[0]))
            .Concat([Event("sourceOpened", "fake-source-1"), Event("sourceOpened", "fake-source-2")]).ToArray();
        var otherResult = await Result(other, repeated);
        Assert.Equal(1, otherResult.AcceptedCount);
        Assert.Equal(6, otherResult.DuplicateOrInvalidCount);
        Assert.Equal(1, otherResult.ArchiveSourcesOpened);
        Assert.False((await G1TestHelper.AchievementAsync(other, "Читатель архива")).Earned);
    }

    [Fact]
    public async Task RealSourceUrlIsAcceptedOnceAndUnknownUrlIsRejected()
    {
        string sourceUrl;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            sourceUrl = await db.Set<ChronologyEvent>().AsNoTracking().Select(item => item.SourceUrl).FirstAsync();
        }

        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var result = await Result(reader,
            Event("sourceOpened", sourceUrl),
            Event("sourceOpened", sourceUrl),
            Event("sourceOpened", "https://invalid.example/fake"));
        Assert.Equal(1, result.AcceptedCount);
        Assert.Equal(2, result.DuplicateOrInvalidCount);
        Assert.Equal(1, result.ArchiveSourcesOpened);
    }

    [Fact]
    public async Task MemorialCollectionRequiresEveryItemAndRejectsOutsideWork()
    {
        using var guest = ApiClient.Create(factory);
        using var collectionResponse = await guest.GetAsync("/api/v1/gamification/memorial/collection");
        Assert.Equal(HttpStatusCode.OK, collectionResponse.StatusCode);
        var collection = await collectionResponse.Content.ReadFromJsonAsync<MemorialCollectionResponse>(TestJson.Options);
        Assert.Equal(3, collection!.Items.Count);
        Assert.All(collection.Items, item =>
        {
            Assert.NotEqual(Guid.Empty, item.WorkId);
            Assert.False(string.IsNullOrWhiteSpace(item.Work.Title));
        });
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var firstTwo = await Result(reader, collection.Items.Take(2)
            .Select(item => Event("collectionItemViewed", item.WorkId)).ToArray());
        Assert.Equal(2, firstTwo.AcceptedCount);
        var partial = await G1TestHelper.AchievementAsync(reader, "Собрание памяти");
        Assert.Equal(2, partial.Progress);
        Assert.False(partial.Earned);
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        var outside = await G1TestHelper.CreatePublishedWorkAsync(factory, owner);
        var completed = await Result(reader,
            Event("collectionItemViewed", collection.Items[2].WorkId),
            Event("collectionItemViewed", outside.WorkId));
        Assert.Equal(1, completed.AcceptedCount);
        Assert.Equal(1, completed.DuplicateOrInvalidCount);
        var earned = await G1TestHelper.AchievementAsync(reader, "Собрание памяти");
        Assert.Equal(3, earned.Progress);
        Assert.Equal(3, earned.Milestone);
        Assert.True(earned.Earned);
        var repeated = await Result(reader, collection.Items
            .Select(item => Event("collectionItemViewed", item.WorkId)).ToArray());
        Assert.Equal(0, repeated.AcceptedCount);
        Assert.Equal(3, repeated.DuplicateOrInvalidCount);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.Equal(3, await db.Set<UserMemorialExploration>().CountAsync(item =>
            item.UserId == reader.UserId && item.Kind == "collectionItem"));
        Assert.Equal(1, await db.Set<UserAchievement>().CountAsync(item =>
            item.UserId == reader.UserId && item.AchievementDefinition.Code == "memorial-collection-1"));
    }

    private async Task<Guid[]> ChronologyIds(int count)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        return await db.Set<ChronologyEvent>().AsNoTracking().OrderBy(item => item.SortOrder)
            .Take(count).Select(item => item.Id).ToArrayAsync();
    }

    private async Task<Guid[]> MemorialWorkIds()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        return await db.Set<Work>().AsNoTracking().Where(item => item.IsMemorial)
            .OrderBy(item => item.Slug).Take(3).Select(item => item.Id).ToArrayAsync();
    }

    private static object Event(string kind, object targetId) => new { kind, targetId = targetId.ToString() };

    private static Task<HttpResponseMessage> Activity(TestAccount reader, params object[] events) =>
        Activity(reader.Client, events);

    private static Task<HttpResponseMessage> Activity(ApiClient client, params object[] events) =>
        client.PostAsJsonAsync("/api/v1/gamification/memorial/activity", new { events });

    private static async Task<MemorialActivityResultDto> Result(TestAccount reader, params object[] events)
    {
        using var response = await Activity(reader, events);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("private", response.Headers.CacheControl?.ToString());
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        return (await response.Content.ReadFromJsonAsync<MemorialActivityResultDto>(TestJson.Options))!;
    }
}
