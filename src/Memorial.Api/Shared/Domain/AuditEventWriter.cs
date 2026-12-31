using Memorial.Api.Infrastructure.Persistence;

namespace Memorial.Api.Shared.Domain;

public static class AuditEventWriter
{
    public static AuditEvent Add(
        MemorialDbContext db,
        Guid? actorUserId,
        string actorRole,
        string action,
        string targetKind,
        Guid targetId,
        string? reasonCode = null,
        DateTimeOffset? occurredAt = null)
    {
        var auditEvent = new AuditEvent
        {
            Id = Guid.NewGuid(),
            ActorUserId = actorUserId,
            ActorRole = actorRole,
            Action = action,
            TargetKind = targetKind,
            TargetId = targetId,
            ReasonCode = reasonCode,
            OccurredAt = occurredAt ?? DateTimeOffset.UtcNow
        };
        db.Set<AuditEvent>().Add(auditEvent);
        return auditEvent;
    }
}
