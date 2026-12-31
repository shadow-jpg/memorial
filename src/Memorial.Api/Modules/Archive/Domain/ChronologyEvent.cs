namespace Memorial.Api.Modules.Archive.Domain;

public enum VerificationStatus
{
    VerifiedBySource,
    NeedsConfirmation
}

public sealed class ChronologyEvent
{
    public Guid Id { get; set; }
    public string DateLabel { get; set; } = string.Empty;
    public int? SortYear { get; set; }
    public int SortOrder { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string SourceUrl { get; set; } = string.Empty;
    public string SourceTitle { get; set; } = string.Empty;
    public VerificationStatus VerificationStatus { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
