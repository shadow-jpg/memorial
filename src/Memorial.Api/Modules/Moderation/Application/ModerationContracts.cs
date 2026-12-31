namespace Memorial.Api.Modules.Moderation.Application;

public sealed record MoratoriumHistoryDto(
    Guid Id,
    string EventType,
    Guid? ActorUserId,
    DateTimeOffset OccurredAt,
    string? ReasonCode,
    string? Note,
    DateTimeOffset? OldEndsAt,
    DateTimeOffset? NewEndsAt,
    bool IsIndefinite);

public sealed record MoratoriumDto(
    Guid Id,
    string TargetType,
    Guid TargetId,
    Guid WorkId,
    Guid? WorkVersionId,
    string ReasonCode,
    string ReasonText,
    string? InternalNote,
    Guid CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset StartsAt,
    DateTimeOffset? EndsAt,
    bool IsIndefinite,
    Guid? LiftedBy,
    DateTimeOffset? LiftedAt,
    string? LiftReason,
    string Status,
    IReadOnlyList<MoratoriumHistoryDto> History);

public sealed record AuthorMoratoriumDto(
    Guid Id,
    string TargetType,
    Guid TargetId,
    Guid WorkId,
    Guid? WorkVersionId,
    string ReasonCode,
    string ReasonText,
    DateTimeOffset CreatedAt,
    DateTimeOffset StartsAt,
    DateTimeOffset? EndsAt,
    bool IsIndefinite,
    DateTimeOffset? LiftedAt,
    string? LiftReason,
    string Status);

public sealed record CreateMoratoriumRequest(
    string? TargetType,
    Guid TargetId,
    string? ReasonCode,
    string? ReasonText,
    string? InternalNote,
    double? DurationHours,
    bool? IsIndefinite,
    Guid? WorkVersionId,
    DateTimeOffset? StartsAt);

public sealed record LiftMoratoriumRequest(string? Reason);
public sealed record ExtendMoratoriumRequest(double? DurationHours, bool? IsIndefinite, string? ReasonText);
public sealed record ChangeMoratoriumReasonRequest(string? ReasonCode, string? ReasonText);
public sealed record CreateModerationAppealRequest(string? Text);

public sealed record ModerationAppealDto(
    Guid Id,
    Guid MoratoriumId,
    Guid AppellantUserId,
    string Text,
    string Status,
    DateTimeOffset CreatedAt,
    Guid? ReviewedByUserId,
    DateTimeOffset? ReviewedAt,
    string? ReviewerNote);

public sealed record ResolveModerationAppealRequest(string? Decision, string? Note);
public sealed record ModerationAppealAcceptedResponse(Guid AppealId, string Status, string Message);

public sealed record UserReputationDto(
    Guid UserId,
    int ConfirmedViolations,
    int OverturnedDecisions,
    int AppealsDecided,
    string Note);

public sealed record ModerationMetricsDto(
    DateTimeOffset GeneratedAt,
    int QueueSize,
    int PendingSubmissionsCount,
    int PendingMemoryBookCount,
    int PendingAppealsCount,
    double? MedianFirstDecisionHours,
    double? P95FirstDecisionHours,
    double? AppealOverturnRate,
    int SampleSizeDecisions,
    int SampleSizeAppeals,
    string Note);

public static class ModerationStats
{
    public static (double Median, double P95) ComputeMedianAndP95(IReadOnlyList<double> values)
    {
        if (values.Count == 0) throw new ArgumentException("At least one value is required.", nameof(values));
        var ordered = values.OrderBy(value => value).ToArray();
        var middle = ordered.Length / 2;
        var median = ordered.Length % 2 == 0
            ? (ordered[middle - 1] + ordered[middle]) / 2
            : ordered[middle];
        var p95Index = Math.Max(0, (int)Math.Ceiling(0.95 * ordered.Length) - 1);
        return (median, ordered[p95Index]);
    }
}
