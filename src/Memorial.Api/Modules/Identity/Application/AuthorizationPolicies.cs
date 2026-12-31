namespace Memorial.Api.Modules.Identity.Application;

public static class AuthorizationPolicies
{
    public const string RequireConfirmedEmail = "RequireConfirmedEmail";
    public const string RequireMfa = "RequireMfa";
    public const string ModerationPolicy = "ModerationPolicy";
    public const string AdminOnly = "AdminOnly";
    public const string MemorialEditorOnly = "MemorialEditorOnly";
    public const string LegalReviewerOnly = "LegalReviewerOnly";
}

public static class MemorialRoles
{
    public const string User = "User";
    public const string Moderator = "Moderator";
    public const string MemorialEditor = "MemorialEditor";
    public const string LegalReviewer = "LegalReviewer";
    public const string Admin = "Admin";

    public static readonly IReadOnlyCollection<string> All =
    [
        User,
        Moderator,
        MemorialEditor,
        LegalReviewer,
        Admin
    ];

    public static bool RequiresMfa(string role)
    {
        return role is Admin or LegalReviewer;
    }
}
