using System.Security.Claims;
using Memorial.Api.Infrastructure.Persistence;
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
[Route("api/v1/reading")]
public sealed class ReadingController(MemorialDbContext db) : ControllerBase
{
    private const int DailyCapSeconds = 16 * 3600;

    [HttpPost("sync")]
    public async Task<ActionResult<PositionSyncResponse>> Sync(
        PositionSyncRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Commands is null || request.Commands.Count is 0 or > 100)
            return BadRequest();

        var userId = CurrentUserId();
        var serverNow = DateTimeOffset.UtcNow;
        var results = new List<PositionSyncResultDto>(request.Commands.Count);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        foreach (var command in request.Commands)
        {
            var current = await db.Set<UserReadingPosition>().SingleOrDefaultAsync(
                position => position.UserId == userId && position.WorkId == command.WorkId,
                cancellationToken);
            if (await db.Set<PositionSyncCommand>().AnyAsync(
                    marker => marker.UserId == userId && marker.CommandId == command.CommandId,
                    cancellationToken))
            {
                results.Add(new PositionSyncResultDto(
                    command.CommandId, command.WorkId, false, ToDto(current), "already_processed"));
                continue;
            }

            var deviceId = command.DeviceId?.Trim() ?? string.Empty;
            var blockId = command.BlockId?.Trim() ?? string.Empty;
            var work = await db.Set<Work>().SingleOrDefaultAsync(item => item.Id == command.WorkId, cancellationToken);
            var part = await db.Set<WorkPart>().SingleOrDefaultAsync(item =>
                item.Id == command.WorkPartId && item.WorkId == command.WorkId, cancellationToken);
            var version = await db.Set<WorkVersion>().SingleOrDefaultAsync(item =>
                item.Id == command.WorkVersionId && item.WorkPartId == command.WorkPartId &&
                item.WorkId == command.WorkId, cancellationToken);
            if (work is null || part is null || version is null)
            {
                if (work is not null && command.CommandId != Guid.Empty)
                {
                    db.Add(new PositionSyncCommand
                    {
                        UserId = userId,
                        CommandId = command.CommandId,
                        WorkId = command.WorkId,
                        Applied = false,
                        ProcessedAt = serverNow
                    });
                    await db.SaveChangesAsync(cancellationToken);
                }

                results.Add(new PositionSyncResultDto(
                    command.CommandId, command.WorkId, false, null, "invalid_part_or_version"));
                continue;
            }

            if (command.CommandId == Guid.Empty || string.IsNullOrWhiteSpace(blockId) ||
                string.IsNullOrWhiteSpace(deviceId) || deviceId.Length > 64)
            {
                if (command.CommandId != Guid.Empty)
                {
                    db.Add(new PositionSyncCommand
                    {
                        UserId = userId,
                        CommandId = command.CommandId,
                        WorkId = command.WorkId,
                        Applied = false,
                        ProcessedAt = serverNow
                    });
                    await db.SaveChangesAsync(cancellationToken);
                }

                results.Add(new PositionSyncResultDto(
                    command.CommandId, command.WorkId, false, null, "invalid_command"));
                continue;
            }

            Normalize(command, blockId, deviceId);
            var deviceState = await db.Set<ReadingPositionDeviceState>().SingleOrDefaultAsync(state =>
                state.UserId == userId && state.WorkId == command.WorkId && state.DeviceId == deviceId,
                cancellationToken);
            if (deviceState is not null &&
                (command.ClientRevision < deviceState.ClientRevision ||
                 (command.ClientRevision == deviceState.ClientRevision && command.UpdatedAt <= deviceState.UpdatedAt)))
            {
                db.Add(new PositionSyncCommand
                {
                    UserId = userId,
                    CommandId = command.CommandId,
                    WorkId = command.WorkId,
                    Applied = false,
                    ProcessedAt = serverNow
                });
                await db.SaveChangesAsync(cancellationToken);
                results.Add(new PositionSyncResultDto(
                    command.CommandId, command.WorkId, false, ToDto(current), "stale_device_command"));
                continue;
            }

            if (deviceState is null)
            {
                deviceState = new ReadingPositionDeviceState
                {
                    UserId = userId,
                    WorkId = command.WorkId,
                    DeviceId = deviceId
                };
                db.Add(deviceState);
            }

            CopyLocator(command, deviceState);
            deviceState.ServerReceivedAt = serverNow;
            var applied = current is null || command.UpdatedAt > current.UpdatedAt ||
                          (command.UpdatedAt == current.UpdatedAt && command.ClientRevision > current.ClientRevision);
            if (current is null)
            {
                current = new UserReadingPosition { UserId = userId, WorkId = command.WorkId };
                db.Add(current);
            }

            if (applied)
            {
                CopyLocator(command, current);
                current.ServerUpdatedAt = serverNow;
                current.LastCommandId = command.CommandId;
            }

            db.Add(new PositionSyncCommand
            {
                UserId = userId,
                CommandId = command.CommandId,
                WorkId = command.WorkId,
                Applied = applied,
                ProcessedAt = serverNow
            });
            await UpdateHistoryAsync(userId, command, cancellationToken);
            await RegisterVisitAndProgressAsync(userId, work, version, blockId, serverNow, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            results.Add(new PositionSyncResultDto(
                command.CommandId, command.WorkId, applied, ToDto(current), null));
        }

        await transaction.CommitAsync(cancellationToken);
        return Ok(new PositionSyncResponse(results));
    }

    [HttpGet("positions")]
    public async Task<ActionResult<PositionDto[]>> Positions(
        [FromQuery] DateTimeOffset? since,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        var query = db.Set<UserReadingPosition>().AsNoTracking().Where(position => position.UserId == userId);
        if (since is not null) query = query.Where(position => position.ServerUpdatedAt >= since);
        var positions = await query.OrderByDescending(position => position.UpdatedAt).Take(1000)
            .ToListAsync(cancellationToken);
        return Ok(positions.Select(position => ToDto(position)).ToArray());
    }

    [HttpGet("progress")]
    public async Task<ActionResult<ReadingProgressDto[]>> Progress(CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        var positions = await db.Set<UserReadingPosition>().AsNoTracking()
            .Where(position => position.UserId == userId).ToListAsync(cancellationToken);
        var partProgress = await db.Set<UserPartProgress>().AsNoTracking()
            .Where(progress => progress.UserId == userId).ToListAsync(cancellationToken);
        var completions = await db.Set<UserWorkCompletion>().AsNoTracking()
            .Where(completion => completion.UserId == userId).ToListAsync(cancellationToken);
        var partIds = partProgress.Select(progress => progress.WorkPartId).ToArray();
        var partWorkIds = await db.Set<WorkPart>().AsNoTracking().Where(part => partIds.Contains(part.Id))
            .Select(part => part.WorkId).ToListAsync(cancellationToken);
        var workIds = positions.Select(position => position.WorkId)
            .Concat(completions.Select(completion => completion.WorkId)).Concat(partWorkIds).Distinct().ToArray();
        var parts = await db.Set<WorkPart>().AsNoTracking().Include(part => part.Versions)
            .Where(part => workIds.Contains(part.WorkId) && part.DeletedAt == null).ToListAsync(cancellationToken);
        var progressByPart = partProgress.ToDictionary(progress => progress.WorkPartId);
        var positionByWork = positions.ToDictionary(position => position.WorkId);
        var completionByWork = completions.ToDictionary(completion => completion.WorkId);
        return Ok(workIds.Select(workId =>
        {
            var workParts = parts.Where(part => part.WorkId == workId && IsNonEmpty(part)).ToArray();
            var completed = workParts.Count(part => progressByPart.GetValueOrDefault(part.Id)?.CompletedAt is not null);
            return new ReadingProgressDto(
                workId,
                completionByWork.GetValueOrDefault(workId)?.CompletedAt,
                completed,
                workParts.Length,
                positionByWork.GetValueOrDefault(workId)?.OverallProgress);
        }).ToArray());
    }

    [HttpPost("activity")]
    public async Task<ActionResult<ReadingActivityResponse>> Activity(
        ReadingActivityRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Intervals is null || request.Intervals.Count is 0 or > 100) return BadRequest();
        var userId = CurrentUserId();
        var now = DateTimeOffset.UtcNow;
        var acceptedCount = 0;
        var rejectedCount = 0;
        var duplicateCount = 0;
        var acceptedSeconds = 0;
        var seen = new HashSet<Guid>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var total = await db.Set<UserReadingTotal>().SingleOrDefaultAsync(item => item.UserId == userId, cancellationToken);
        if (total is null)
        {
            total = new UserReadingTotal { UserId = userId };
            db.Add(total);
            await db.SaveChangesAsync(cancellationToken);
        }

        foreach (var interval in request.Intervals)
        {
            if (seen.Contains(interval.IntervalId) || await db.Set<ActiveReadingInterval>().AnyAsync(
                    item => item.UserId == userId && item.IntervalId == interval.IntervalId,
                    cancellationToken))
            {
                duplicateCount++;
                continue;
            }

            var startedAt = interval.StartedAt.ToUniversalTime();
            var endedAt = interval.EndedAt.ToUniversalTime();
            var duration = (endedAt - startedAt).TotalSeconds;
            var validOwnership = await db.Set<WorkPart>().AnyAsync(part =>
                part.Id == interval.WorkPartId && part.WorkId == interval.WorkId, cancellationToken) &&
                await db.Set<Work>().AnyAsync(work => work.Id == interval.WorkId, cancellationToken);
            if (!interval.WasVisible || !interval.HadInteraction || !validOwnership ||
                endedAt <= startedAt || endedAt > now.AddMinutes(5) || startedAt < now.AddDays(-7) ||
                duration is < 1 or > 1800 || interval.ActiveSeconds < 1 || interval.ActiveSeconds > 1800 ||
                interval.ActiveSeconds > duration + 15)
            {
                rejectedCount++;
                continue;
            }

            var utcDate = DateOnly.FromDateTime(startedAt.UtcDateTime);
            var dailySeconds = await db.Set<ActiveReadingInterval>()
                .Where(item => item.UserId == userId && item.UtcDate == utcDate)
                .SumAsync(item => (int?)item.ActiveSeconds, cancellationToken) ?? 0;
            if (interval.ActiveSeconds > DailyCapSeconds - dailySeconds)
            {
                rejectedCount++;
                continue;
            }

            seen.Add(interval.IntervalId);
            db.Add(new ActiveReadingInterval
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                IntervalId = interval.IntervalId,
                WorkId = interval.WorkId,
                WorkPartId = interval.WorkPartId,
                StartedAt = startedAt,
                EndedAt = endedAt,
                ActiveSeconds = interval.ActiveSeconds,
                WasVisible = interval.WasVisible,
                HadInteraction = interval.HadInteraction,
                UtcDate = utcDate,
                ReceivedAt = now
            });
            total.TotalActiveSeconds += interval.ActiveSeconds;
            acceptedCount++;
            acceptedSeconds += interval.ActiveSeconds;
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return Ok(new ReadingActivityResponse(
            acceptedCount, rejectedCount, duplicateCount, acceptedSeconds, total.TotalActiveSeconds));
    }

    private async Task UpdateHistoryAsync(
        Guid userId,
        PositionCommandDto command,
        CancellationToken cancellationToken)
    {
        var history = await db.Set<ReadingHistoryEntry>().SingleOrDefaultAsync(entry =>
            entry.UserId == userId && entry.WorkId == command.WorkId && entry.WorkPartId == command.WorkPartId,
            cancellationToken);
        if (history is null)
        {
            db.Add(new ReadingHistoryEntry
            {
                UserId = userId,
                WorkId = command.WorkId,
                WorkPartId = command.WorkPartId,
                LastReadAt = command.UpdatedAt
            });
        }
        else if (command.UpdatedAt > history.LastReadAt)
        {
            history.LastReadAt = command.UpdatedAt;
        }
    }

    private async Task RegisterVisitAndProgressAsync(
        Guid userId,
        Work work,
        WorkVersion version,
        string blockId,
        DateTimeOffset serverNow,
        CancellationToken cancellationToken)
    {
        var textBlocks = version.Blocks.Where(block =>
            block.Type is ContentBlockType.Text or ContentBlockType.Quote &&
            !string.IsNullOrWhiteSpace(block.BlockId)).ToArray();
        if (textBlocks.Any(block => block.BlockId == blockId) &&
            !await db.Set<UserBlockVisit>().AnyAsync(visit =>
                visit.UserId == userId && visit.WorkPartId == version.WorkPartId && visit.BlockId == blockId,
                cancellationToken))
        {
            db.Add(new UserBlockVisit
            {
                UserId = userId,
                WorkPartId = version.WorkPartId,
                BlockId = blockId,
                FirstVisitedAt = serverNow
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        var progress = await db.Set<UserPartProgress>().SingleOrDefaultAsync(item =>
            item.UserId == userId && item.WorkPartId == version.WorkPartId, cancellationToken);
        if (progress is null)
        {
            progress = new UserPartProgress { UserId = userId, WorkPartId = version.WorkPartId };
            db.Add(progress);
        }

        progress.TextBlockCount = textBlocks.Length;
        progress.VisitedTextBlocks = await db.Set<UserBlockVisit>().CountAsync(visit =>
            visit.UserId == userId && visit.WorkPartId == version.WorkPartId, cancellationToken);
        progress.UpdatedAt = serverNow;
        if (progress.TextBlockCount > 0 && progress.CompletedAt is null &&
            progress.VisitedTextBlocks >= Math.Max(1, (int)Math.Ceiling(progress.TextBlockCount * 0.8)))
            progress.CompletedAt = serverNow;
        await db.SaveChangesAsync(cancellationToken);

        var parts = await db.Set<WorkPart>().AsNoTracking().Include(part => part.Versions)
            .Where(part => part.WorkId == work.Id && part.DeletedAt == null).ToListAsync(cancellationToken);
        var nonEmptyParts = parts.Where(IsNonEmpty).ToArray();
        var nonEmptyPartIds = nonEmptyParts.Select(part => part.Id).ToArray();
        var completedParts = await db.Set<UserPartProgress>().AsNoTracking().CountAsync(item =>
            item.UserId == userId && nonEmptyPartIds.Contains(item.WorkPartId) && item.CompletedAt != null,
            cancellationToken);
        if (nonEmptyParts.Length > 0 && completedParts * 5 >= nonEmptyParts.Length * 4 &&
            !await db.Set<UserWorkCompletion>().AnyAsync(item => item.UserId == userId && item.WorkId == work.Id,
                cancellationToken))
        {
            db.Add(new UserWorkCompletion
            {
                UserId = userId,
                WorkId = work.Id,
                CompletedAt = serverNow,
                WorkType = work.Type.ToString(),
                AuthorId = work.AuthorId
            });
        }
    }

    private static bool IsNonEmpty(WorkPart part)
    {
        var version = part.Versions.SingleOrDefault(item => item.Id == part.CurrentPublishedVersionId);
        return version is not null && version.Blocks.Any(block =>
            block.Type is ContentBlockType.Text or ContentBlockType.Quote &&
            !string.IsNullOrWhiteSpace(block.BlockId));
    }

    private static void Normalize(PositionCommandDto command, string blockId, string deviceId)
    {
        command.BlockId = blockId;
        command.DeviceId = deviceId;
        command.CharacterOffset = Math.Max(0, command.CharacterOffset);
        command.TextPrefix = Truncate(command.TextPrefix, 120);
        command.TextSuffix = Truncate(command.TextSuffix, 120);
        command.ReaderSettingsHash = Truncate(command.ReaderSettingsHash, 64);
        command.BlockScrollRatio = double.IsFinite(command.BlockScrollRatio) ? Math.Clamp(command.BlockScrollRatio, 0, 1) : 0;
        command.OverallProgress = double.IsFinite(command.OverallProgress) ? Math.Clamp(command.OverallProgress, 0, 100) : 0;
        command.ViewportWidth = Math.Max(0, command.ViewportWidth);
        command.ViewportHeight = Math.Max(0, command.ViewportHeight);
        command.ClientRevision = Math.Max(0, command.ClientRevision);
        var utcTicks = command.UpdatedAt.ToUniversalTime().Ticks;
        command.UpdatedAt = new DateTimeOffset(utcTicks - utcTicks % 10, TimeSpan.Zero);
    }

    private static string Truncate(string? value, int length) =>
        (value ?? string.Empty)[..Math.Min((value ?? string.Empty).Length, length)];

    private static void CopyLocator(PositionCommandDto source, UserReadingPosition target)
    {
        target.WorkPartId = source.WorkPartId;
        target.WorkVersionId = source.WorkVersionId;
        target.BlockId = source.BlockId;
        target.CharacterOffset = source.CharacterOffset;
        target.TextPrefix = source.TextPrefix;
        target.TextSuffix = source.TextSuffix;
        target.BlockScrollRatio = source.BlockScrollRatio;
        target.ViewportWidth = source.ViewportWidth;
        target.ViewportHeight = source.ViewportHeight;
        target.ReaderSettingsHash = source.ReaderSettingsHash;
        target.DeviceId = source.DeviceId;
        target.ClientRevision = source.ClientRevision;
        target.UpdatedAt = source.UpdatedAt;
        target.OverallProgress = source.OverallProgress;
    }

    private static void CopyLocator(PositionCommandDto source, ReadingPositionDeviceState target)
    {
        target.WorkPartId = source.WorkPartId;
        target.WorkVersionId = source.WorkVersionId;
        target.BlockId = source.BlockId;
        target.CharacterOffset = source.CharacterOffset;
        target.TextPrefix = source.TextPrefix;
        target.TextSuffix = source.TextSuffix;
        target.BlockScrollRatio = source.BlockScrollRatio;
        target.ViewportWidth = source.ViewportWidth;
        target.ViewportHeight = source.ViewportHeight;
        target.ReaderSettingsHash = source.ReaderSettingsHash;
        target.ClientRevision = source.ClientRevision;
        target.UpdatedAt = source.UpdatedAt;
        target.OverallProgress = source.OverallProgress;
    }

    private static PositionDto? ToDto(UserReadingPosition? position) => position is null ? null : new PositionDto(
        position.WorkId, position.WorkPartId, position.WorkVersionId, position.BlockId,
        position.CharacterOffset, position.TextPrefix, position.TextSuffix, position.BlockScrollRatio,
        position.ViewportWidth, position.ViewportHeight, position.ReaderSettingsHash, position.DeviceId,
        position.ClientRevision, position.UpdatedAt, position.OverallProgress, position.ServerUpdatedAt);

    private Guid CurrentUserId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
