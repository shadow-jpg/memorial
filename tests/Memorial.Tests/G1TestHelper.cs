using System.Net;
using System.Net.Http.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Gamification.Application;
using Memorial.Api.Modules.Reading.Application;
using Memorial.Api.Modules.Reading.Domain;
using Memorial.Api.Modules.Recommendations.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed record G1Work(
    Guid WorkId,
    Guid AuthorId,
    Guid PartId,
    Guid VersionId,
    string Title,
    string[] BlockIds,
    AccessModel AccessModel);

public static class G1TestHelper
{
    public static async Task<G1Work> CreatePublishedWorkAsync(
        MemorialApiFactory factory,
        TestAccount owner,
        WorkType type = WorkType.Book,
        string[]? tags = null,
        int? publicationYear = null,
        int blockCount = 5,
        AccessModel accessModel = AccessModel.Free,
        bool isMemorial = false)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        var utcNow = DateTimeOffset.UtcNow;
        var author = await db.Set<Author>().SingleOrDefaultAsync(item => item.UserId == owner.UserId);
        if (author is null)
        {
            author = new Author
            {
                Id = Guid.NewGuid(),
                UserId = owner.UserId,
                Slug = $"g1-author-{owner.UserId:N}",
                DisplayName = owner.Email,
                Biography = "Тестовый автор G1",
                CreatedAt = utcNow,
                UpdatedAt = utcNow
            };
            db.Add(author);
        }

        var workId = Guid.NewGuid();
        var partId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var title = $"G1 {type} {workId:N}";
        var blockIds = Enumerable.Range(0, blockCount).Select(_ => Guid.NewGuid().ToString("N")).ToArray();
        db.Add(new Work
        {
            Id = workId,
            AuthorId = author.Id,
            OwnerUserId = owner.UserId,
            Title = title,
            Slug = $"g1-{workId:N}",
            Type = type,
            Annotation = "Опубликованная тестовая работа G1",
            PublicationYear = publicationYear,
            IsCompleted = true,
            AccessModel = accessModel,
            AnonymousAccessAllowed = accessModel == AccessModel.Free,
            IsMemorial = isMemorial,
            HasPublicText = accessModel != AccessModel.MetadataOnly,
            RightsStatus = RightsStatus.Confirmed,
            Status = WorkStatus.Published,
            ModerationStatus = ModerationStatus.Approved,
            SubmissionStatus = "approved",
            IndexingPolicyAllows = true,
            IsSearchIndexVisible = true,
            PublishedAt = utcNow.AddDays(-1),
            Tags = tags ?? ["g1"],
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        });
        db.Add(new WorkPart
        {
            Id = partId,
            WorkId = workId,
            Title = "Первая часть",
            Slug = "part-1",
            Order = 1,
            CurrentPublishedVersionId = versionId,
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        });
        db.Add(new WorkVersion
        {
            Id = versionId,
            WorkId = workId,
            WorkPartId = partId,
            VersionNumber = 1,
            IsDraft = false,
            ChangeSummary = "Опубликованная редакция G1",
            CreatedAt = utcNow,
            Blocks = blockIds.Select((blockId, index) => new ContentBlock
            {
                BlockId = blockId,
                Type = ContentBlockType.Text,
                Text = $"Текстовый блок G1 {index + 1}"
            }).ToList()
        });
        await db.SaveChangesAsync();
        return new G1Work(workId, author.Id, partId, versionId, title, blockIds, accessModel);
    }

    public static async Task VisitBlocksAsync(
        TestAccount reader,
        G1Work work,
        int count,
        long revisionStart = 1,
        DateTimeOffset? startedAt = null)
    {
        startedAt ??= DateTimeOffset.UtcNow.AddHours(-2);
        var commands = work.BlockIds.Take(count).Select((blockId, index) => new PositionCommandDto
        {
            CommandId = Guid.NewGuid(),
            WorkId = work.WorkId,
            WorkPartId = work.PartId,
            WorkVersionId = work.VersionId,
            BlockId = blockId,
            CharacterOffset = 1,
            TextPrefix = "prefix",
            TextSuffix = "suffix",
            BlockScrollRatio = 0.5,
            ViewportWidth = 1000,
            ViewportHeight = 800,
            ReaderSettingsHash = "g1-settings",
            DeviceId = "g1-device",
            ClientRevision = revisionStart + index,
            UpdatedAt = startedAt.Value.AddSeconds(index * 10),
            OverallProgress = (index + 1) * 100d / work.BlockIds.Length
        }).ToArray();
        var response = await E1TestHelper.SyncAsync(reader, commands);
        Assert.Equal(count, response.Results.Count);
        Assert.All(response.Results, result => Assert.True(result.Applied, result.Reason));
    }

    public static async Task CompleteAsync(TestAccount reader, G1Work work)
    {
        var required = Math.Max(1, (int)Math.Ceiling(work.BlockIds.Length * 0.8));
        await VisitBlocksAsync(reader, work, required);
        await Task.Delay(15);
    }

    public static async Task AddHourAsync(TestAccount reader, G1Work work)
    {
        var now = DateTimeOffset.UtcNow;
        var intervals = new[]
        {
            Interval(work, now.AddSeconds(-3700)),
            Interval(work, now.AddSeconds(-1800))
        };
        var result = await E1TestHelper.ActivityAsync(reader, intervals);
        Assert.Equal(2, result.AcceptedCount);
        Assert.Equal(3600, result.AcceptedSeconds);
    }

    public static async Task<GamificationMeDto> MeAsync(TestAccount reader)
    {
        using var response = await reader.Client.GetAsync("/api/v1/gamification/me");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("private", response.Headers.CacheControl?.ToString());
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        return (await response.Content.ReadFromJsonAsync<GamificationMeDto>(TestJson.Options))!;
    }

    public static async Task<AchievementDto> AchievementAsync(TestAccount reader, string name)
    {
        var me = await MeAsync(reader);
        return Assert.Single(me.Achievements, item => item.Name == name);
    }

    public static async Task<RecommendationFeedDto> ForYouAsync(ApiClient client, int limit = 30)
    {
        using var response = await client.GetAsync($"/api/v1/recommendations/for-you?limit={limit}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RecommendationFeedDto>(TestJson.Options))!;
    }

    private static ActiveReadingIntervalInputDto Interval(G1Work work, DateTimeOffset startedAt) => new()
    {
        IntervalId = Guid.NewGuid(),
        WorkId = work.WorkId,
        WorkPartId = work.PartId,
        StartedAt = startedAt,
        EndedAt = startedAt.AddSeconds(1800),
        ActiveSeconds = 1800,
        WasVisible = true,
        HadInteraction = true
    };
}
