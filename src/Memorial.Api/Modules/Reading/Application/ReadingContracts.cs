namespace Memorial.Api.Modules.Reading.Application;

public sealed class PositionCommandDto
{
    public Guid CommandId { get; set; }
    public Guid WorkId { get; set; }
    public Guid WorkPartId { get; set; }
    public Guid WorkVersionId { get; set; }
    public string BlockId { get; set; } = string.Empty;
    public int CharacterOffset { get; set; }
    public string TextPrefix { get; set; } = string.Empty;
    public string TextSuffix { get; set; } = string.Empty;
    public double BlockScrollRatio { get; set; }
    public int ViewportWidth { get; set; }
    public int ViewportHeight { get; set; }
    public string ReaderSettingsHash { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
    public long ClientRevision { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public double OverallProgress { get; set; }
}

public sealed record PositionDto(
    Guid WorkId,
    Guid WorkPartId,
    Guid WorkVersionId,
    string BlockId,
    int CharacterOffset,
    string TextPrefix,
    string TextSuffix,
    double BlockScrollRatio,
    int ViewportWidth,
    int ViewportHeight,
    string ReaderSettingsHash,
    string DeviceId,
    long ClientRevision,
    DateTimeOffset UpdatedAt,
    double OverallProgress,
    DateTimeOffset ServerUpdatedAt);

public sealed record PositionSyncResultDto(
    Guid CommandId,
    Guid WorkId,
    bool Applied,
    PositionDto? Position,
    string? Reason);

public sealed class PositionSyncRequest
{
    public List<PositionCommandDto> Commands { get; set; } = [];
}

public sealed record PositionSyncResponse(IReadOnlyList<PositionSyncResultDto> Results);

public sealed record ReadingProgressDto(
    Guid WorkId,
    DateTimeOffset? CompletedAt,
    int CompletedPartsCount,
    int TotalPartsCount,
    double? OverallProgress);

public sealed class ActiveReadingIntervalInputDto
{
    public Guid IntervalId { get; set; }
    public Guid WorkId { get; set; }
    public Guid WorkPartId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset EndedAt { get; set; }
    public int ActiveSeconds { get; set; }
    public bool WasVisible { get; set; }
    public bool HadInteraction { get; set; }
}

public sealed class ReadingActivityRequest
{
    public List<ActiveReadingIntervalInputDto> Intervals { get; set; } = [];
}

public sealed record ReadingActivityResponse(
    int AcceptedCount,
    int RejectedCount,
    int DuplicateCount,
    int AcceptedSeconds,
    long TotalActiveSeconds);
