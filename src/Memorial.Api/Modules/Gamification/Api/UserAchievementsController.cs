using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Gamification.Application;
using Memorial.Api.Modules.Gamification.Domain;
using Memorial.Api.Modules.Identity.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Gamification.Api;

[ApiController]
[AllowAnonymous]
[Route("api/v1/users")]
public sealed class UserAchievementsController(MemorialDbContext db) : ControllerBase
{
    [HttpGet("{userId:guid}/achievements")]
    public async Task<ActionResult<PublicAchievementsDto>> Achievements(
        Guid userId,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var user = await db.Set<ApplicationUser>().AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == userId, cancellationToken);
        if (user is null) return NotFound();
        var settings = await db.Set<UserGamificationSettings>().AsNoTracking()
            .SingleOrDefaultAsync(item => item.UserId == userId, cancellationToken);
        if (settings is not { AchievementsEnabled: true, ShowPublic: true })
            return Ok(new PublicAchievementsDto(false, null, 0, []));
        var achievements = await (
            from earned in db.Set<UserAchievement>().AsNoTracking()
            where earned.UserId == userId
            join definition in db.Set<AchievementDefinition>().AsNoTracking()
                on earned.AchievementDefinitionId equals definition.Id
            orderby earned.EarnedAt, earned.Id
            select new PublicEarnedAchievementDto(
                definition.Code,
                definition.Name,
                definition.Description,
                definition.Category,
                earned.EarnedAt))
            .ToListAsync(cancellationToken);
        return Ok(new PublicAchievementsDto(true, user.DisplayName, achievements.Count, achievements));
    }
}
