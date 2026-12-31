using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Reading.Domain;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Reading.Application;

public interface INotificationWriter
{
    Task NotifyUserAsync(
        MemorialDbContext db,
        Guid userId,
        string type,
        string title,
        string body,
        string url,
        Guid? workId,
        string dedupKey,
        DateTimeOffset utcNow,
        CancellationToken ct = default);
}

public sealed class NotificationWriter : INotificationWriter
{
    public async Task NotifyUserAsync(
        MemorialDbContext db,
        Guid userId,
        string type,
        string title,
        string body,
        string url,
        Guid? workId,
        string dedupKey,
        DateTimeOffset utcNow,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(dedupKey))
            throw new ArgumentException("DedupKey is required.", nameof(dedupKey));
        if (db.ChangeTracker.Entries<NotificationItem>().Any(entry =>
                entry.Entity.UserId == userId && entry.Entity.DedupKey == dedupKey) ||
            await db.Set<NotificationItem>().AnyAsync(
                item => item.UserId == userId && item.DedupKey == dedupKey,
                ct)) return;

        db.Add(new NotificationItem
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Type = Truncate(type, 32),
            Title = Truncate(title, 300),
            Body = Truncate(body, 1000),
            Url = url.StartsWith('/') && !url.StartsWith("//", StringComparison.Ordinal) ? url : "/library",
            WorkId = workId,
            DedupKey = Truncate(dedupKey, 500),
            CreatedAt = utcNow
        });
    }

    private static string Truncate(string value, int length)
    {
        var normalized = value?.Trim() ?? string.Empty;
        return normalized[..Math.Min(normalized.Length, length)];
    }
}
