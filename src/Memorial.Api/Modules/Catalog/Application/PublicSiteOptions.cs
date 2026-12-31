namespace Memorial.Api.Modules.Catalog.Application;

public sealed class PublicSiteOptions
{
    public const string SectionName = "PublicSite";

    public string BaseUrl { get; set; } = "http://localhost:4200";

    public string GetBaseUrl()
    {
        var baseUrl = BaseUrl.Trim().TrimEnd('/');
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("PublicSite:BaseUrl must be an absolute HTTP(S) URL.");
        }

        return baseUrl;
    }
}
