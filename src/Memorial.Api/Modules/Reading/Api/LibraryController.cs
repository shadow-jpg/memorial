using System.Security.Claims;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Application;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Reading.Application;
using Memorial.Api.Modules.Reading.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Reading.Api;

[ApiController]
[Authorize]
[PrivateNoStore]
[Route("api/v1/library")]
public sealed class LibraryController(MemorialDbContext db) : ControllerBase
{
    [HttpGet("items")]
    public async Task<ActionResult<LibraryItemDto[]>> Items(
        [FromQuery] string? shelf,
        CancellationToken cancellationToken)
    {
        if (!TryParseShelf(shelf, out var parsedShelf)) return BadRequest();
        var userId = CurrentUserId();
        var query = db.Set<LibraryEntry>().AsNoTracking().Include(entry => entry.Work).ThenInclude(work => work.Author)
            .Where(entry => entry.UserId == userId);
        if (parsedShelf is not null) query = query.Where(entry => entry.Shelf == parsedShelf);
        var entries = await query.OrderByDescending(entry => entry.UpdatedAt).ToListAsync(cancellationToken);
        return Ok(await ToLibraryItemsAsync(entries, cancellationToken));
    }

    [HttpGet("favorites")]
    public async Task<ActionResult<LibraryItemDto[]>> Favorites(CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        var entries = await db.Set<LibraryEntry>().AsNoTracking()
            .Include(entry => entry.Work).ThenInclude(work => work.Author)
            .Where(entry => entry.UserId == userId && entry.IsFavorite)
            .OrderByDescending(entry => entry.UpdatedAt).ToListAsync(cancellationToken);
        return Ok(await ToLibraryItemsAsync(entries, cancellationToken));
    }

    [HttpPut("items/{workId:guid}")]
    public async Task<ActionResult<LibraryItemDto>> UpsertItem(
        Guid workId,
        UpdateLibraryItemRequest request,
        CancellationToken cancellationToken)
    {
        LibraryShelf? shelf = null;
        if (request.Shelf is not null)
        {
            if (!TryParseShelf(request.Shelf, out shelf)) return BadRequest();
        }

        var userId = CurrentUserId();
        var now = DateTimeOffset.UtcNow;
        var work = await db.Set<Work>().Include(item => item.Author).PubliclyVisible(db, now)
            .SingleOrDefaultAsync(item => item.Id == workId, cancellationToken);
        if (work is null) return NotFound();
        var entry = await db.Set<LibraryEntry>().SingleOrDefaultAsync(
            item => item.UserId == userId && item.WorkId == workId, cancellationToken);
        if (entry is null)
        {
            entry = new LibraryEntry
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                WorkId = workId,
                Shelf = shelf ?? LibraryShelf.Reading,
                IsFavorite = request.IsFavorite ?? false,
                AddedAt = now,
                UpdatedAt = now
            };
            db.Add(entry);
        }
        else
        {
            if (shelf is not null) entry.Shelf = shelf.Value;
            if (request.IsFavorite is not null) entry.IsFavorite = request.IsFavorite.Value;
            entry.UpdatedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        var position = await db.Set<UserReadingPosition>().AsNoTracking().SingleOrDefaultAsync(
            item => item.UserId == userId && item.WorkId == workId, cancellationToken);
        var partCount = await db.Set<WorkPart>().Where(part => part.WorkId == workId)
            .PubliclyVisibleParts(db, now).CountAsync(cancellationToken);
        return Ok(new LibraryItemDto(
            workId, ShelfName(entry.Shelf), entry.IsFavorite, entry.AddedAt, entry.UpdatedAt,
            PublicCatalogService.ToSummary(work, now, partCount), position?.OverallProgress));
    }

    [HttpPost("items/{workId:guid}/remove")]
    public async Task<IActionResult> RemoveItem(Guid workId, CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        var entry = await db.Set<LibraryEntry>().SingleOrDefaultAsync(
            item => item.UserId == userId && item.WorkId == workId, cancellationToken);
        if (entry is not null)
        {
            db.Remove(entry);
            await db.SaveChangesAsync(cancellationToken);
        }

        return Ok(new { removed = true });
    }

    [HttpGet("history")]
    public async Task<ActionResult<LibraryHistoryItemDto[]>> History(CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        var now = DateTimeOffset.UtcNow;
        var entries = await db.Set<ReadingHistoryEntry>().AsNoTracking()
            .Include(entry => entry.Work).ThenInclude(work => work.Author)
            .Include(entry => entry.WorkPart).ThenInclude(part => part.Versions)
            .Where(entry => entry.UserId == userId)
            .OrderByDescending(entry => entry.LastReadAt).Take(50).ToListAsync(cancellationToken);
        var workIds = entries.Select(entry => entry.WorkId).ToArray();
        var partCounts = await PublicPartCountsAsync(workIds, cancellationToken);
        var publicWorkIds = (await db.Set<Work>().AsNoTracking().Where(work => workIds.Contains(work.Id))
            .PubliclyVisible(db, now).Select(work => work.Id).ToListAsync(cancellationToken)).ToHashSet();
        var partIds = entries.Select(entry => entry.WorkPartId).ToArray();
        var publicPartIds = (await db.Set<WorkPart>().AsNoTracking().Where(part => partIds.Contains(part.Id))
            .PubliclyVisibleParts(db, now).Select(part => part.Id).ToListAsync(cancellationToken)).ToHashSet();
        return Ok(entries.Select(entry =>
        {
            var isPublic = publicWorkIds.Contains(entry.WorkId);
            var part = entry.WorkPart;
            var partVisible = publicPartIds.Contains(part.Id);
            return new LibraryHistoryItemDto(
                entry.WorkId, entry.WorkPartId, entry.LastReadAt,
                isPublic ? PublicCatalogService.ToSummary(entry.Work, now, partCounts.GetValueOrDefault(entry.WorkId)) : null,
                partVisible ? part.Title : null);
        }).ToArray());
    }

    [HttpPut("subscriptions/{authorId:guid}")]
    public async Task<IActionResult> UpdateSubscription(
        Guid authorId,
        UpdateSubscriptionRequest request,
        CancellationToken cancellationToken)
    {
        if (!await db.Set<Author>().AnyAsync(author => author.Id == authorId, cancellationToken)) return NotFound();
        var userId = CurrentUserId();
        var subscription = await db.Set<AuthorSubscription>().SingleOrDefaultAsync(
            item => item.UserId == userId && item.AuthorId == authorId, cancellationToken);
        if (request.Subscribed && subscription is null)
        {
            db.Add(new AuthorSubscription
            {
                UserId = userId,
                AuthorId = authorId,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync(cancellationToken);
        }
        else if (!request.Subscribed && subscription is not null)
        {
            db.Remove(subscription);
            await db.SaveChangesAsync(cancellationToken);
        }

        return Ok(new { authorId, subscribed = request.Subscribed });
    }

    [HttpGet("subscriptions")]
    public async Task<ActionResult<AuthorSubscriptionDto[]>> Subscriptions(CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        return Ok(await db.Set<AuthorSubscription>().AsNoTracking().Include(item => item.Author)
            .Where(item => item.UserId == userId).OrderBy(item => item.Author.DisplayName)
            .Select(item => new AuthorSubscriptionDto(
                item.AuthorId, item.Author.DisplayName, item.Author.Slug, item.CreatedAt))
            .ToArrayAsync(cancellationToken));
    }

    [HttpGet("notifications")]
    public async Task<ActionResult<NotificationsResponse>> Notifications(CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        var notifications = await VisibleNotificationsAsync(userId, cancellationToken);
        return Ok(new NotificationsResponse(
            notifications.Count(item => item.ReadAt is null),
            notifications.Take(50).Select(ToDto).ToArray()));
    }

    [HttpPost("notifications/read")]
    public async Task<IActionResult> ReadNotifications(
        ReadNotificationsRequest request,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        var query = db.Set<NotificationItem>().Where(item => item.UserId == userId && item.ReadAt == null);
        if (!request.All)
        {
            var ids = (request.Ids ?? []).Select(value => Guid.TryParse(value, out var id) ? id : Guid.Empty)
                .Where(id => id != Guid.Empty).ToArray();
            query = query.Where(item => ids.Contains(item.Id));
        }

        var notifications = await query.ToListAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        foreach (var notification in notifications) notification.ReadAt = now;
        await db.SaveChangesAsync(cancellationToken);
        var visible = await VisibleNotificationsAsync(userId, cancellationToken);
        return Ok(new { unreadCount = visible.Count(item => item.ReadAt is null) });
    }

    private async Task<LibraryItemDto[]> ToLibraryItemsAsync(
        IReadOnlyCollection<LibraryEntry> entries,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var workIds = entries.Select(entry => entry.WorkId).ToArray();
        var partCounts = await PublicPartCountsAsync(workIds, cancellationToken);
        var positions = await db.Set<UserReadingPosition>().AsNoTracking()
            .Where(position => position.UserId == CurrentUserId() && workIds.Contains(position.WorkId))
            .ToDictionaryAsync(position => position.WorkId, position => position.OverallProgress, cancellationToken);
        var publicWorkIds = (await db.Set<Work>().AsNoTracking().Where(work => workIds.Contains(work.Id))
            .PubliclyVisible(db, now).Select(work => work.Id).ToListAsync(cancellationToken)).ToHashSet();
        return entries.Select(entry =>
        {
            var isPublic = publicWorkIds.Contains(entry.WorkId);
            return new LibraryItemDto(
                entry.WorkId, ShelfName(entry.Shelf), entry.IsFavorite, entry.AddedAt, entry.UpdatedAt,
                isPublic ? PublicCatalogService.ToSummary(
                    entry.Work, now, partCounts.GetValueOrDefault(entry.WorkId)) : null,
                positions.GetValueOrDefault(entry.WorkId));
        }).ToArray();
    }

    private async Task<Dictionary<Guid, int>> PublicPartCountsAsync(
        Guid[] workIds,
        CancellationToken cancellationToken)
    {
        return await db.Set<WorkPart>().AsNoTracking().Where(part => workIds.Contains(part.WorkId))
            .PubliclyVisibleParts(db, DateTimeOffset.UtcNow).GroupBy(part => part.WorkId)
            .Select(group => new { WorkId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.WorkId, item => item.Count, cancellationToken);
    }

    private async Task<List<NotificationItem>> VisibleNotificationsAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var notifications = await db.Set<NotificationItem>().AsNoTracking().Include(item => item.Work)
            .Where(item => item.UserId == userId).OrderByDescending(item => item.CreatedAt)
            .ToListAsync(cancellationToken);
        var workIds = notifications.Where(item => item.WorkId is not null).Select(item => item.WorkId!.Value).ToArray();
        var publicWorkIds = (await db.Set<Work>().AsNoTracking().Where(work => workIds.Contains(work.Id))
            .PubliclyVisible(db, now).Select(work => work.Id).ToListAsync(cancellationToken)).ToHashSet();
        var partIds = notifications.Where(item => item.Type == "newPart" && TryGetNotificationPartId(item, out _))
            .Select(item =>
            {
                TryGetNotificationPartId(item, out var partId);
                return partId;
            }).ToArray();
        var publicPartIds = (await db.Set<WorkPart>().AsNoTracking().Where(part => partIds.Contains(part.Id))
            .PubliclyVisibleParts(db, now).Select(part => part.Id).ToListAsync(cancellationToken)).ToHashSet();
        foreach (var notification in notifications.Where(item => item.WorkId is not null && !publicWorkIds.Contains(item.WorkId.Value)))
            notification.Work = null!;
        return notifications.Where(item => item.Type switch
        {
            "newWork" => item.WorkId is not null && publicWorkIds.Contains(item.WorkId.Value),
            "newPart" => item.WorkId is not null && publicWorkIds.Contains(item.WorkId.Value) &&
                         TryGetNotificationPartId(item, out var partId) && publicPartIds.Contains(partId),
            _ => true
        }).ToList();
    }

    private static bool TryGetNotificationPartId(NotificationItem item, out Guid partId)
    {
        return Guid.TryParse(item.DedupKey.StartsWith("sub:newPart:", StringComparison.Ordinal)
            ? item.DedupKey["sub:newPart:".Length..]
            : null, out partId);
    }

    private static NotificationDto ToDto(NotificationItem item)
    {
        var available = item.WorkId is null ||
                        item.Work is not null && PublicVisibility.HasPublicMetadata(item.Work, DateTimeOffset.UtcNow);
        return new NotificationDto(
            item.Id, item.Type, item.Title, item.Body,
            available ? item.Url : "/studio", item.WorkId, item.CreatedAt, item.ReadAt, available);
    }

    private static bool TryParseShelf(string? value, out LibraryShelf? shelf)
    {
        shelf = value switch
        {
            null => null,
            "reading" => LibraryShelf.Reading,
            "later" => LibraryShelf.Later,
            "finished" => LibraryShelf.Finished,
            _ => null
        };
        return value is null || shelf is not null;
    }

    private static string ShelfName(LibraryShelf shelf) => shelf switch
    {
        LibraryShelf.Reading => "reading",
        LibraryShelf.Later => "later",
        LibraryShelf.Finished => "finished",
        _ => throw new ArgumentOutOfRangeException(nameof(shelf))
    };

    private Guid CurrentUserId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
