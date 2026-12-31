using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Media.Domain;

namespace Memorial.Api.Modules.Publishing.Domain;

public sealed class WorkVersionMedia
{
    public Guid WorkVersionId { get; set; }
    public WorkVersion WorkVersion { get; set; } = null!;
    public Guid MediaAssetId { get; set; }
    public MediaAsset MediaAsset { get; set; } = null!;
    public Guid WorkId { get; set; }
}
