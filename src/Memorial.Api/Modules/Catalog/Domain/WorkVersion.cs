namespace Memorial.Api.Modules.Catalog.Domain;

public enum ContentBlockType
{
    Text,
    Heading,
    Quote,
    Image,
    Footnote,
    PageBreak
}

public sealed class ContentBlock
{
    public string BlockId { get; set; } = string.Empty;
    public ContentBlockType Type { get; set; }
    public string? Text { get; set; }
    public int? Level { get; set; }
    public Guid? MediaAssetId { get; set; }
    public string? ImageUrl { get; set; }
    public string? Alt { get; set; }
    public string? Caption { get; set; }
    public string? Source { get; set; }
    public string? Rights { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    public bool IsExternal { get; set; }
}

public sealed class WorkVersion
{
    public Guid Id { get; set; }
    public Guid WorkPartId { get; set; }
    public WorkPart WorkPart { get; set; } = null!;
    public Guid WorkId { get; set; }
    public int VersionNumber { get; set; }
    public List<ContentBlock> Blocks { get; set; } = [];
    public string ChangeSummary { get; set; } = string.Empty;
    public bool IsDraft { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
