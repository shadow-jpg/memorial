using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Moderation.Domain;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Moderation.Application;

public sealed class MoratoriumValidationException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>Core-методы не сохраняют изменения и не отправляют уведомления.</summary>
public interface IMoratoriumService
{
    Task<Moratorium> CreateCoreAsync(
        MemorialDbContext db,
        string targetType,
        Guid targetId,
        string reasonCode,
        string reasonText,
        string? internalNote,
        double? durationHours,
        bool isIndefinite,
        Guid? workVersionId,
        DateTimeOffset startsAt,
        Guid? createdBy,
        string actorRole,
        CancellationToken ct);

    Task<bool> LiftCoreAsync(
        MemorialDbContext db,
        Guid moratoriumId,
        string liftReason,
        Guid liftedByUserId,
        string actorRole,
        DateTimeOffset utcNow,
        CancellationToken ct);
}

public sealed class MoratoriumService : IMoratoriumService
{
    public static readonly string[] AllowedReasonCodes =
    [
        "rights-claim", "illegal-content", "harassment", "spam", "personal-data", "court-order", "other-policy"
    ];

    public async Task<Moratorium> CreateCoreAsync(
        MemorialDbContext db,
        string targetType,
        Guid targetId,
        string reasonCode,
        string reasonText,
        string? internalNote,
        double? durationHours,
        bool isIndefinite,
        Guid? workVersionId,
        DateTimeOffset startsAt,
        Guid? createdBy,
        string actorRole,
        CancellationToken ct)
    {
        var normalizedTargetType = NormalizeTargetType(targetType);
        var normalizedReasonCode = NormalizeReasonCode(reasonCode);
        var normalizedReasonText = NormalizeReasonText(reasonText);
        var hours = ValidateDuration(durationHours, isIndefinite);
        var normalizedStartsAt = startsAt.ToUniversalTime();
        Work? work;
        Guid? defaultVersionId = null;
        if (normalizedTargetType == "work")
        {
            work = await db.Set<Work>().SingleOrDefaultAsync(item => item.Id == targetId, ct);
        }
        else
        {
            var part = await db.Set<WorkPart>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == targetId, ct);
            if (part is not null)
            {
                defaultVersionId = part.CurrentPublishedVersionId;
                work = await db.Set<Work>().SingleOrDefaultAsync(item => item.Id == part.WorkId, ct);
            }
            else
            {
                work = null;
            }
        }

        if (work is null)
            throw new MoratoriumValidationException("moratorium_target_not_found", "Объект моратория не найден.");
        if (createdBy is null)
            throw new MoratoriumValidationException("created_by_required", "Исполнитель моратория обязателен.");

        var selectedVersionId = defaultVersionId;
        if (workVersionId is not null && await db.Set<WorkVersion>().AsNoTracking().AnyAsync(
                version => version.Id == workVersionId && version.WorkId == work.Id, ct))
        {
            selectedVersionId = workVersionId;
        }

        var now = normalizedStartsAt;
        var moratorium = new Moratorium
        {
            Id = Guid.NewGuid(),
            TargetType = normalizedTargetType,
            TargetId = targetId,
            WorkId = work.Id,
            WorkVersionId = selectedVersionId,
            ReasonCode = normalizedReasonCode,
            ReasonText = normalizedReasonText,
            InternalNote = string.IsNullOrWhiteSpace(internalNote) ? null : internalNote.Trim(),
            CreatedBy = createdBy.Value,
            CreatedAt = DateTimeOffset.UtcNow,
            StartsAt = now,
            EndsAt = isIndefinite ? null : now.AddHours(hours),
            InitialEndsAt = isIndefinite ? null : now.AddHours(hours),
            IsIndefinite = isIndefinite
        };
        db.Add(moratorium);
        db.Add(new MoratoriumHistoryEntry
        {
            Id = Guid.NewGuid(),
            MoratoriumId = moratorium.Id,
            EventType = "created",
            ActorUserId = createdBy,
            OccurredAt = DateTimeOffset.UtcNow,
            ReasonCode = normalizedReasonCode,
            Note = normalizedReasonText,
            NewEndsAt = moratorium.EndsAt,
            IsIndefinite = isIndefinite
        });
        if (normalizedTargetType == "work") work.IsSearchIndexVisible = false;
        return moratorium;
    }

    public async Task<bool> LiftCoreAsync(
        MemorialDbContext db,
        Guid moratoriumId,
        string liftReason,
        Guid liftedByUserId,
        string actorRole,
        DateTimeOffset utcNow,
        CancellationToken ct)
    {
        var moratorium = await db.Set<Moratorium>().SingleOrDefaultAsync(item => item.Id == moratoriumId, ct);
        if (moratorium is null || moratorium.LiftedAt is not null) return false;
        var reason = liftReason?.Trim() ?? string.Empty;
        if (reason.Length == 0)
            throw new MoratoriumValidationException("lift_reason_required", "Причина снятия обязательна.");

        moratorium.LiftedAt = utcNow.ToUniversalTime();
        moratorium.LiftedBy = liftedByUserId;
        moratorium.LiftReason = reason;
        db.Add(new MoratoriumHistoryEntry
        {
            Id = Guid.NewGuid(),
            MoratoriumId = moratorium.Id,
            EventType = "lifted",
            ActorUserId = liftedByUserId,
            OccurredAt = utcNow.ToUniversalTime(),
            ReasonCode = moratorium.ReasonCode,
            Note = reason,
            OldEndsAt = moratorium.EndsAt,
            NewEndsAt = moratorium.EndsAt,
            IsIndefinite = moratorium.IsIndefinite
        });
        return true;
    }

    public static double ValidateDuration(double? durationHours, bool isIndefinite)
    {
        if (isIndefinite) return 0;
        var hours = durationHours ?? 48;
        if (!double.IsFinite(hours) || hours is < 12 or > 168)
            throw new MoratoriumValidationException(
                "moratorium_duration_out_of_range", "Срок моратория должен быть от 12 до 168 часов.");
        return hours;
    }

    public static string NormalizeTargetType(string? targetType)
    {
        var normalized = targetType?.Trim().ToLowerInvariant();
        if (normalized is not ("work" or "part"))
            throw new MoratoriumValidationException("invalid_target_type", "Тип цели должен быть work или part.");
        return normalized;
    }

    public static string NormalizeReasonCode(string? reasonCode)
    {
        var normalized = reasonCode?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!AllowedReasonCodes.Contains(normalized, StringComparer.Ordinal))
            throw new MoratoriumValidationException("invalid_reason_code", "Неизвестный код причины.");
        return normalized;
    }

    public static string NormalizeReasonText(string? reasonText)
    {
        var normalized = reasonText?.Trim() ?? string.Empty;
        if (normalized.Length < 5)
            throw new MoratoriumValidationException("reason_required", "Обоснование должно содержать не менее 5 символов.");
        if (normalized.Length > 4000)
            throw new MoratoriumValidationException("reason_required", "Обоснование слишком длинное.");
        return normalized;
    }
}
