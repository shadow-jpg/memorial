namespace Memorial.Api.Modules.Archive.Domain;

public enum ArchiveMediaKind
{
    Manuscript,
    Photograph,
    Illustration,
    Audio
}

public sealed class ArchiveMediaItem
{
    public Guid Id { get; set; }
    public ArchiveMediaKind Kind { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string Alt { get; set; } = string.Empty;
    public string Caption { get; set; } = string.Empty;
    public string? SourceUrl { get; set; }
    public string Rights { get; set; } = string.Empty;
    public string? Transcript { get; set; }
    public bool TranscriptVerified { get; set; }
    public int? DurationSeconds { get; set; }
    public bool IsPublished { get; set; }
    public int SortOrder { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
