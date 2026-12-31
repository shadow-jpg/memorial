using System.Security.Claims;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Archive.Application;
using Memorial.Api.Modules.Archive.Domain;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Identity.Domain;
using Memorial.Api.Shared.Api;
using Memorial.Api.Shared.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Archive.Api;

[ApiController]
public sealed class MemoryBookController(MemorialDbContext db) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet("api/v1/public/memorial/memory-book")]
    public async Task<ActionResult<PublicMemoryBookResponse>> PublicEntries(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var items = await db.Set<MemoryBookEntry>().AsNoTracking().Where(item => item.Status == "approved")
            .OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Take(100)
            .Select(item => new PublicMemoryBookEntryDto(item.Id, item.AuthorDisplayName, item.Text, item.CreatedAt))
            .ToListAsync(cancellationToken);
        return Ok(new PublicMemoryBookResponse(items));
    }

    [Authorize(Policy = AuthorizationPolicies.RequireConfirmedEmail)]
    [HttpPost("api/v1/memorial/memory-book")]
    public async Task<IActionResult> Submit(SubmitMemoryBookRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var text = request.Text?.Trim() ?? string.Empty;
        if (text.Length is < 10 or > 2000)
            return ApiProblem.Create(400, "invalid_memory_book_text", "Текст должен содержать от 10 до 2000 символов.");
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var key = request.IdempotencyKey?.Trim();
        if (key?.Length > 200) key = key[..200];
        if (!string.IsNullOrEmpty(key) && await db.Set<MemoryBookEntry>().AsNoTracking().AnyAsync(
                item => item.AuthorUserId == userId && item.IdempotencyKey == key, cancellationToken))
            return Accepted(new SubmitMemoryBookResponse("pending", "Запись отправлена на премодерацию."));
        var user = await db.Set<ApplicationUser>().AsNoTracking().SingleAsync(item => item.Id == userId,
            cancellationToken);
        var displayName = !string.IsNullOrWhiteSpace(user.DisplayName) ? user.DisplayName.Trim() : user.Email ?? "Читатель";
        displayName = displayName[..Math.Min(displayName.Length, 80)];
        var now = DateTimeOffset.UtcNow;
        var entry = new MemoryBookEntry
        {
            Id = Guid.NewGuid(),
            AuthorUserId = userId,
            AuthorDisplayName = displayName,
            Text = text,
            Status = "pending",
            CreatedAt = now,
            SpamSuspected = !string.IsNullOrWhiteSpace(request.Website),
            IdempotencyKey = string.IsNullOrEmpty(key) ? null : key
        };
        db.Add(entry);
        AuditEventWriter.Add(db, userId, "Author", "memoryBook.submitted", "memoryBookEntry", entry.Id, null, now);
        await db.SaveChangesAsync(cancellationToken);
        return Accepted(new SubmitMemoryBookResponse("pending", "Запись отправлена на премодерацию."));
    }
}
