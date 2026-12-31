using Memorial.Api.Modules.Catalog.Application;

namespace Memorial.Api.Modules.Recommendations.Application;

public sealed record RecommendationItemDto(
    WorkSummaryDto Work,
    string Reason,
    string ReasonCode,
    string[] MatchedTags);

public sealed record RecommendationFeedDto(
    IReadOnlyList<RecommendationItemDto> Items,
    bool IsPersonalized,
    string? ColdStartReason);

public sealed record SetFeedbackRequest(string? Feedback);

public sealed record UserWorkFeedbackDto(Guid WorkId, string? Feedback, DateTimeOffset UpdatedAt);

public sealed record NotInterestedItemDto(Guid WorkId, DateTimeOffset CreatedAt, WorkSummaryDto? Work);

public sealed record NotInterestedResponse(IReadOnlyList<NotInterestedItemDto> Items);
