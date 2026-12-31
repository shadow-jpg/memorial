using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Reading.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class ReaderContractAlignmentTests(MediaApiFactory factory) : IClassFixture<MediaApiFactory>
{
    [Fact]
    public async Task AngularReaderSyncAndLibraryPayloadsMatchRealCamelCaseJson()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        using var guest = ApiClient.Create(factory);
        var published = await E1TestHelper.CreatePublishedWorkAsync(factory, author, moderator, "Angular reader contract", blockCount: 2);

        using (var response = await guest.GetAsync($"/api/v1/reader/works/{published.Work.Id}"))
        using (var json = await ReadJson(response, HttpStatusCode.OK))
        {
            var root = json.RootElement;
            Assert.Equal(published.Work.Id, root.GetProperty("workId").GetGuid());
            Assert.Equal(published.Work.AuthorId, root.GetProperty("authorId").GetGuid());
            Assert.Equal("free", root.GetProperty("accessModel").GetString());
            Assert.Equal(JsonValueKind.Array, root.GetProperty("parts").ValueKind);
            Assert.Equal(published.Part.Id, root.GetProperty("defaultPartId").GetGuid());
        }

        using (var response = await guest.GetAsync(
                   $"/api/v1/reader/works/{published.Work.Id}/parts/{published.Part.Id}/content"))
        using (var json = await ReadJson(response, HttpStatusCode.OK))
        {
            var root = json.RootElement;
            Assert.False(root.GetProperty("restrictCopying").GetBoolean());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("deliveryToken").ValueKind);
            Assert.False(root.GetProperty("isPreview").GetBoolean());
            Assert.False(root.GetProperty("isPaidFullContent").GetBoolean());
            Assert.Equal(2, root.GetProperty("blocks").GetArrayLength());
            Assert.DoesNotContain("private, no-store", root.GetRawText(), StringComparison.Ordinal);
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.True(response.Headers.CacheControl?.Private);
        }

        var command = E1TestHelper.Command(published, deviceId: "angular-device", clientRevision: 7,
            updatedAt: DateTimeOffset.UtcNow.AddMinutes(-1), overallProgress: 17, blockId: "block-1");
        using (var response = await reader.Client.PostAsJsonAsync("/api/v1/reading/sync", new
        {
            commands = new[] { command }
        }))
        using (var json = await ReadJson(response, HttpStatusCode.OK))
        {
            var result = Assert.Single(json.RootElement.GetProperty("results").EnumerateArray());
            Assert.Equal(command.CommandId, result.GetProperty("commandId").GetGuid());
            Assert.Equal(command.WorkId, result.GetProperty("workId").GetGuid());
            Assert.True(result.GetProperty("applied").GetBoolean());
            var position = result.GetProperty("position");
            Assert.Equal("angular-device", position.GetProperty("deviceId").GetString());
            Assert.Equal(7, position.GetProperty("clientRevision").GetInt64());
            Assert.Equal("block-1", position.GetProperty("blockId").GetString());
            Assert.Equal(JsonValueKind.Number, position.GetProperty("characterOffset").ValueKind);
            Assert.Equal(JsonValueKind.Number, position.GetProperty("blockScrollRatio").ValueKind);
            Assert.Equal(JsonValueKind.String, position.GetProperty("readerSettingsHash").ValueKind);
            Assert.Equal(JsonValueKind.String, position.GetProperty("updatedAt").ValueKind);
            Assert.Equal(JsonValueKind.String, position.GetProperty("serverUpdatedAt").ValueKind);
            Assert.Equal(JsonValueKind.Null, result.GetProperty("reason").ValueKind);
        }

        using (var response = await reader.Client.GetAsync("/api/v1/reading/positions"))
        using (var json = await ReadJson(response, HttpStatusCode.OK))
        {
            var position = Assert.Single(json.RootElement.EnumerateArray());
            Assert.Equal(command.WorkPartId, position.GetProperty("workPartId").GetGuid());
            Assert.Equal(command.WorkVersionId, position.GetProperty("workVersionId").GetGuid());
            Assert.Equal(17, position.GetProperty("overallProgress").GetDouble());
        }

        using (var response = await reader.Client.PutAsJsonAsync($"/api/v1/library/items/{published.Work.Id}", new
        {
            shelf = "later",
            isFavorite = true
        }))
        using (var json = await ReadJson(response, HttpStatusCode.OK))
        {
            Assert.Equal("later", json.RootElement.GetProperty("shelf").GetString());
            Assert.True(json.RootElement.GetProperty("isFavorite").GetBoolean());
            Assert.Equal(published.Work.Title, json.RootElement.GetProperty("work").GetProperty("title").GetString());
            Assert.Equal(17, json.RootElement.GetProperty("progress").GetDouble());
        }

        using (var deleted = await author.Client.PostAsJsonAsync(
                   $"/api/v1/studio/works/{published.Work.Id}/soft-delete", new { reason = "Contract null work" }))
            Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        using (var response = await reader.Client.GetAsync("/api/v1/library/items"))
        using (var json = await ReadJson(response, HttpStatusCode.OK))
        {
            var item = Assert.Single(json.RootElement.EnumerateArray());
            Assert.Equal(JsonValueKind.Null, item.GetProperty("work").ValueKind);
            Assert.DoesNotContain(published.Work.Title, json.RootElement.GetRawText(), StringComparison.Ordinal);
        }

        using (var response = await reader.Client.PostAsJsonAsync(
                   $"/api/v1/library/items/{published.Work.Id}/remove", new { }))
        using (var json = await ReadJson(response, HttpStatusCode.OK))
            Assert.True(json.RootElement.GetProperty("removed").GetBoolean());
    }

    [Fact]
    public async Task OneHundredFakeBlockIdsCannotCreateVisitsOrCompletionAndDuplicateActivityCountsOnce()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var published = await E1TestHelper.CreatePublishedWorkAsync(factory, author, moderator, "Fake block flood", blockCount: 10);
        var started = DateTimeOffset.UtcNow.AddMinutes(-20);
        var commands = Enumerable.Range(1, 100).Select(index => E1TestHelper.Command(
            published,
            deviceId: "angular-offline-device",
            clientRevision: index,
            updatedAt: started.AddSeconds(index),
            blockId: $"fake-block-{index}")).ToArray();
        var sync = await E1TestHelper.SyncAsync(reader, commands);
        Assert.Equal(100, sync.Results.Count);
        Assert.All(sync.Results, result => Assert.True(result.Applied));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            Assert.Equal(0, await db.Set<UserBlockVisit>().CountAsync(item => item.UserId == reader.UserId));
            Assert.Equal(0, await db.Set<UserPartProgress>().Where(item => item.UserId == reader.UserId)
                .Select(item => item.VisitedTextBlocks).SingleAsync());
            Assert.False(await db.Set<UserWorkCompletion>().AnyAsync(item =>
                item.UserId == reader.UserId && item.WorkId == published.Work.Id));
        }

        var interval = E1TestHelper.Interval(published);
        var duplicate = E1TestHelper.Interval(published);
        duplicate.IntervalId = interval.IntervalId;
        duplicate.StartedAt = interval.StartedAt;
        duplicate.EndedAt = interval.EndedAt;
        var activity = await E1TestHelper.ActivityAsync(reader, interval, duplicate);
        Assert.Equal(1, activity.AcceptedCount);
        Assert.Equal(1, activity.DuplicateCount);
        Assert.Equal(0, activity.RejectedCount);
        Assert.Equal(600, activity.AcceptedSeconds);
        Assert.Equal(600, activity.TotalActiveSeconds);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            db.Set<UserReadingPosition>().RemoveRange(db.Set<UserReadingPosition>().Where(item => item.UserId == reader.UserId));
            await db.SaveChangesAsync();
        }
        using var progressResponse = await reader.Client.GetAsync("/api/v1/reading/progress");
        using var progressJson = await ReadJson(progressResponse, HttpStatusCode.OK);
        var progress = Assert.Single(progressJson.RootElement.EnumerateArray());
        Assert.Equal(JsonValueKind.Null, progress.GetProperty("overallProgress").ValueKind);
        Assert.Equal(JsonValueKind.Null, progress.GetProperty("completedAt").ValueKind);
    }

    private static async Task<JsonDocument> ReadJson(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected,
            $"Expected {(int)expected}, got {(int)response.StatusCode}. Body: {body}");
        return JsonDocument.Parse(body);
    }
}
