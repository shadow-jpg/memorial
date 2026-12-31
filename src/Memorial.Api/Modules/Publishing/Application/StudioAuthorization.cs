using System.Security.Claims;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Identity.Application;

namespace Memorial.Api.Modules.Publishing.Application;

public sealed record StudioActor(Guid UserId, bool IsAdmin, bool IsModerator, bool IsMemorialEditor)
{
    public string RoleLabel => IsAdmin
        ? MemorialRoles.Admin
        : IsModerator
            ? MemorialRoles.Moderator
            : IsMemorialEditor
                ? MemorialRoles.MemorialEditor
                : "Author";
}

public interface IStudioAuthorization
{
    StudioActor GetActor(ClaimsPrincipal principal);
    bool CanEdit(StudioActor actor, Work work);
    string? DeleteDenialCode(StudioActor actor, Work work);
}

public sealed class StudioAuthorization : IStudioAuthorization
{
    public StudioActor GetActor(ClaimsPrincipal principal)
    {
        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            throw new UnauthorizedAccessException();
        }

        return new StudioActor(
            userId,
            principal.IsInRole(MemorialRoles.Admin),
            principal.IsInRole(MemorialRoles.Moderator),
            principal.IsInRole(MemorialRoles.MemorialEditor));
    }

    public bool CanEdit(StudioActor actor, Work work)
    {
        if (actor.IsAdmin)
        {
            return true;
        }

        return work.IsMemorial
            ? actor.IsMemorialEditor
            : work.OwnerUserId == actor.UserId;
    }

    public string? DeleteDenialCode(StudioActor actor, Work work)
    {
        if (actor.IsAdmin)
        {
            return null;
        }

        if (actor.IsModerator)
        {
            return "moderator_delete_forbidden";
        }

        if (actor.IsMemorialEditor)
        {
            return "memorial_editor_no_delete";
        }

        return !work.IsMemorial && work.OwnerUserId == actor.UserId
            ? null
            : "not_owner";
    }
}
