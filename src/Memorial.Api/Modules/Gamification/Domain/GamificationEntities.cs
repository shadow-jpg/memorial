namespace Memorial.Api.Modules.Gamification.Domain;

public sealed class AchievementDefinition
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public int Milestone { get; set; }
    public string UnitLabel { get; set; } = string.Empty;
    public string RuleType { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class UserAchievement
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid AchievementDefinitionId { get; set; }
    public AchievementDefinition AchievementDefinition { get; set; } = null!;
    public DateTimeOffset EarnedAt { get; set; }
    public string CalculationSource { get; set; } = string.Empty;
    public int DefinitionVersion { get; set; }
}

public sealed class UserGamificationSettings
{
    public Guid UserId { get; set; }
    public bool AchievementsEnabled { get; set; } = true;
    public bool ShowPublic { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class PurchaseRecord
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid WorkId { get; set; }
    public Guid AuthorId { get; set; }
    public DateTimeOffset PurchasedAt { get; set; }
    public DateTimeOffset? RefundedAt { get; set; }
    public Guid? RecordedByUserId { get; set; }
    public string Source { get; set; } = string.Empty;
    public string? IdempotencyKey { get; set; }
}

public sealed class UserMemorialExploration
{
    public Guid UserId { get; set; }
    public string Kind { get; set; } = string.Empty;
    public string TargetKey { get; set; } = string.Empty;
    public DateTimeOffset FirstOpenedAt { get; set; }
}
