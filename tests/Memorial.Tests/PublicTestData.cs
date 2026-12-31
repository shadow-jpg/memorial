using System.Net;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed record InsertedTestWork(Guid WorkId, Guid PartId, Guid VersionId);

public static class PublicTestData
{
    public static async Task<string> GetSuccessStringAsync(MemorialApiFactory factory, string path)
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"GET {path} returned {(int)response.StatusCode}: {content}");
        return content;
    }

    public static async Task<InsertedTestWork> InsertWorkAsync(
        MemorialApiFactory factory,
        string slug,
        string textMarker,
        WorkStatus status = WorkStatus.Published,
        ModerationStatus moderationStatus = ModerationStatus.Approved,
        AccessModel accessModel = AccessModel.Free,
        DateTimeOffset? publishedAt = null,
        RightsStatus rightsStatus = RightsStatus.Confirmed)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        var authorId = await db.Set<Author>()
            .Where(author => author.Slug == "marta-vereskova-demo")
            .Select(author => author.Id)
            .SingleAsync();
        var utcNow = DateTimeOffset.UtcNow;
        var workId = Guid.NewGuid();
        var partId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        db.Add(new Work
        {
            Id = workId,
            AuthorId = authorId,
            Title = $"Тестовая запись {slug}",
            Slug = slug,
            Type = WorkType.Prose,
            Annotation = "Техническая запись для интеграционной проверки видимости.",
            PublicationYear = 2026,
            IsCompleted = false,
            AccessModel = accessModel,
            AnonymousAccessAllowed = accessModel == AccessModel.Free,
            HasPublicText = true,
            RightsStatus = rightsStatus,
            Status = status,
            ModerationStatus = moderationStatus,
            ModerationRejectionReason = moderationStatus == ModerationStatus.Rejected
                ? "Внутренняя причина отклонения не должна быть публичной."
                : null,
            IndexingPolicyAllows = true,
            PublishedAt = publishedAt ?? utcNow.AddMinutes(-5),
            Tags = ["тестовая-видимость"],
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        });
        db.Add(new WorkPart
        {
            Id = partId,
            WorkId = workId,
            Title = "Тестовая часть",
            Slug = "test-part",
            Order = 1,
            CurrentPublishedVersionId = versionId,
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        });
        db.Add(new WorkVersion
        {
            Id = versionId,
            WorkPartId = partId,
            WorkId = workId,
            VersionNumber = 1,
            Blocks =
            [
                new ContentBlock
                {
                    BlockId = Guid.NewGuid().ToString("N"),
                    Type = ContentBlockType.Text,
                    Text = textMarker
                }
            ],
            ChangeSummary = "Тестовая опубликованная версия.",
            CreatedAt = utcNow
        });
        await db.SaveChangesAsync();
        return new InsertedTestWork(workId, partId, versionId);
    }
}
