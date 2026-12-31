namespace Memorial.Api.Modules.Media.Application;

public sealed class MediaOptions
{
    public const string SectionName = "Media";
    public long MaxBytes { get; set; } = 15_728_640;
    public int MaxMegapixels { get; set; } = 40;
    public int MaxDimension { get; set; } = 12_000;
}
