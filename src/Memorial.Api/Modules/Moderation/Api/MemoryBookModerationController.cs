using System.Security.Claims;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Archive.Application;
using Memorial.Api.Modules.Archive.Domain;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Shared.Api;
using Memorial.Api.Shared.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Moderation.Api;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.ModerationPolicy)]
[Route("api/v1/moderation/memory-book")]
public sealed class MemoryBookModerationController(MemorialDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? status, CancellationToken cancellationToken)
    {
        var normalizedStatus = status?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(normalizedStatus) && normalizedStatus is not ("pending" or "approved" or "rejected"))
            return ApiProblem.Create(400, "invalid_memory_book_status", "Неизвестный статус записи.");
        var query = db.Set<MemoryBookEntry>().AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(normalizedStatus)) query = query.Where(item => item.Status == normalizedStatus);
        var entries = await query.OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Take(200)
            .ToListAsync(cancellationToken);
        return Ok(new StaffMemoryBookResponse(entries.Select(ToDto).ToArray()));
    }

    [HttpPost("{id:guid}/approve")]
    public Task<IActionResult> Approve(Guid id, ApproveMemoryBookRequest request, CancellationToken cancellationToken)
    {
        return DecideAsync(id, "approved", null, "memoryBook.approved", cancellationToken);
    }

    [HttpPost("{id:guid}/reject")]
    public Task<IActionResult> Reject(Guid id, RejectMemoryBookRequest request, CancellationToken cancellationToken)
    {
        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length < 3)
            return Task.FromResult<IActionResult>(ApiProblem.Create(400, "moderation_reason_required",
                "Причина отклонения должна содержать не менее 3 символов."));
        return DecideAsync(id, "rejected", reason, "memoryBook.rejected", cancellationToken);
    }

    [HttpPost("{id:guid}/return-to-pending")]
    public Task<IActionResult> ReturnToPending(Guid id, CancellationToken cancellationToken)
    {
        return DecideAsync(id, "pending", null, "memoryBook.returnedToPending", cancellationToken);
    }

    private async Task<IActionResult> DecideAsync(
        Guid id,
        string status,
        string? reason,
        string action,
        CancellationToken cancellationToken)
    {
        var entry = await db.Set<MemoryBookEntry>().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (entry is null) return NotFound();
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var now = DateTimeOffset.UtcNow;
        entry.Status = status;
        entry.ModerationReason = reason;
        entry.ModeratedAt = status == "pending" ? null : now;
        entry.ModeratedBy = status == "pending" ? null : userId;
        AuditEventWriter.Add(db, userId, User.IsInRole(MemorialRoles.Admin) ? MemorialRoles.Admin : MemorialRoles.Moderator,
            action, "memoryBookEntry", id, reason, now);
        await db.SaveChangesAsync(cancellationToken);
        return Ok(ToDto(entry));
    }

    private static StaffMemoryBookEntryDto ToDto(MemoryBookEntry entry)
    {
        return new StaffMemoryBookEntryDto(entry.Id, entry.AuthorUserId, entry.AuthorDisplayName, entry.Text,
            entry.Status, entry.CreatedAt, entry.ModeratedAt, entry.ModerationReason, entry.SpamSuspected);
    }
}
