using System.Net;
using System.Net.Http.Json;
using Memorial.Api.Modules.Publishing.Application;
using Memorial.Api.Modules.Reading.Application;
using Xunit;

namespace Memorial.Tests;

public sealed record E1Work(
    StudioWorkDto Work,
    StudioPartDto Part,
    StudioVersionDto Version);

public static class E1TestHelper
{
    public static async Task<E1Work> CreatePublishedWorkAsync(
        MediaApiFactory factory,
        TestAccount author,
        TestAccount moderator,
        string title,
        string accessModel = "free",
        bool restrictCopying = false,
        int blockCount = 1,
        bool isPreview = false,
        bool isMemorial = false)
    {
        var work = await D1TestHelper.CreateWorkAsync(
            author, title, accessModel, restrictCopying, isMemorial);
        using var partResponse = await author.Client.PostAsJsonAsync($"/api/v1/studio/works/{work.Id}/parts", new
        {
            title = "Первая часть",
            isPreview
        });
        Assert.Equal(HttpStatusCode.Created, partResponse.StatusCode);
        var part = (await partResponse.Content.ReadFromJsonAsync<StudioPartDto>(TestJson.Options))!;
        var blocks = Enumerable.Range(1, blockCount)
            .Select(index => D1TestHelper.TextBlock($"Текст {title} блок {index}", $"block-{index}")).ToArray();
        var version = await D1TestHelper.SaveDraftAsync(author, part.Id, blocks);
        await D1TestHelper.PublishAsync(author, moderator, work.Id);
        return new E1Work(work, part, version);
    }

    public static PositionCommandDto Command(
        E1Work work,
        string deviceId = "device-1",
        long clientRevision = 1,
        DateTimeOffset? updatedAt = null,
        double overallProgress = 10,
        string? blockId = null)
    {
        return new PositionCommandDto
        {
            CommandId = Guid.NewGuid(),
            WorkId = work.Work.Id,
            WorkPartId = work.Part.Id,
            WorkVersionId = work.Version.Id,
            BlockId = blockId ?? work.Version.Blocks[0].BlockId,
            CharacterOffset = 2,
            TextPrefix = "prefix",
            TextSuffix = "suffix",
            BlockScrollRatio = 0.25,
            ViewportWidth = 800,
            ViewportHeight = 600,
            ReaderSettingsHash = "settings",
            DeviceId = deviceId,
            ClientRevision = clientRevision,
            UpdatedAt = updatedAt ?? DateTimeOffset.UtcNow,
            OverallProgress = overallProgress
        };
    }

    public static async Task<PositionSyncResponse> SyncAsync(
        TestAccount account,
        params PositionCommandDto[] commands)
    {
        using var response = await account.Client.PostAsJsonAsync("/api/v1/reading/sync", new { commands });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PositionSyncResponse>(TestJson.Options))!;
    }

    public static ActiveReadingIntervalInputDto Interval(
        E1Work work,
        int activeSeconds = 600,
        DateTimeOffset? startedAt = null,
        bool wasVisible = true,
        bool hadInteraction = true)
    {
        var started = startedAt ?? DateTimeOffset.UtcNow.AddSeconds(-Math.Max(activeSeconds, 600) - 60);
        return new ActiveReadingIntervalInputDto
        {
            IntervalId = Guid.NewGuid(),
            WorkId = work.Work.Id,
            WorkPartId = work.Part.Id,
            StartedAt = started,
            EndedAt = started.AddSeconds(Math.Max(activeSeconds, 600)),
            ActiveSeconds = activeSeconds,
            WasVisible = wasVisible,
            HadInteraction = hadInteraction
        };
    }

    public static async Task<ReadingActivityResponse> ActivityAsync(
        TestAccount account,
        params ActiveReadingIntervalInputDto[] intervals)
    {
        using var response = await account.Client.PostAsJsonAsync("/api/v1/reading/activity", new { intervals });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ReadingActivityResponse>(TestJson.Options))!;
    }
}
