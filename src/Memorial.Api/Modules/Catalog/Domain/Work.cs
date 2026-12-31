namespace Memorial.Api.Modules.Catalog.Domain;

public enum WorkType
{
    Poem,
    LongPoem,
    Prose,
    Collection,
    Book
}

public enum AccessModel
{
    Free,
    Paid,
    MetadataOnly
}

public enum RightsStatus
{
    Pending,
    Confirmed
}

public enum WorkStatus
{
    Draft,
    Published,
    Archived
}

public enum ModerationStatus
{
    Pending,
    Approved,
    Rejected
}

public sealed class Work
{
    public Guid Id { get; set; }
    public Guid AuthorId { get; set; }
    public Guid? OwnerUserId { get; set; }
    public Author Author { get; set; } = null!;
    public string Title { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public WorkType Type { get; set; }
    public string Annotation { get; set; } = string.Empty;
    public string? Isbn { get; set; }
    public int? PublicationYear { get; set; }
    public bool IsCompleted { get; set; }
    public AccessModel AccessModel { get; set; }
    public bool AnonymousAccessAllowed { get; set; }
    public bool IsMemorial { get; set; }
    public bool HasPublicText { get; set; }
    public RightsStatus RightsStatus { get; set; }
    public WorkStatus Status { get; set; }
    public ModerationStatus ModerationStatus { get; set; }
    public string SubmissionStatus { get; set; } = "none";
    public bool IsSubmittedForReview { get; set; }
    public bool RestrictCopying { get; set; }
    public Guid? CoverMediaId { get; set; }
    public bool HasSoldCopies { get; set; }
    public string? ModerationRejectionReason { get; set; }
    public bool IndexingPolicyAllows { get; set; } = true;
    public bool IsSearchIndexVisible { get; set; } = true;
    public bool PendingVisibilityReindex { get; set; }
    public DateTimeOffset? LastVisibilityIndexAt { get; set; }
    public DateTimeOffset? LastSubmittedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? DeletedBy { get; set; }
    public string? DeleteReason { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public string[] Tags { get; set; } = [];
    public string? CoverUrl { get; set; }
    public string? CoverAlt { get; set; }
    public string? SourceUrl { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public List<WorkPart> Parts { get; set; } = [];
}
