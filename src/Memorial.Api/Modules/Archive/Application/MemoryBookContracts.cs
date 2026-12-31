namespace Memorial.Api.Modules.Archive.Application;

public sealed record PublicMemoryBookEntryDto(
    Guid Id,
    string AuthorDisplayName,
    string Text,
    DateTimeOffset CreatedAt);

public sealed record PublicMemoryBookResponse(IReadOnlyList<PublicMemoryBookEntryDto> Items);
public sealed record SubmitMemoryBookRequest(string? Text, string? Website, string? IdempotencyKey);
public sealed record SubmitMemoryBookResponse(string Status, string Message);

public sealed record StaffMemoryBookEntryDto(
    Guid Id,
    Guid AuthorUserId,
    string AuthorDisplayName,
    string Text,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModeratedAt,
    string? ModerationReason,
    bool SpamSuspected);

public sealed record StaffMemoryBookResponse(IReadOnlyList<StaffMemoryBookEntryDto> Items);
public sealed record ApproveMemoryBookRequest(string? Note);
public sealed record RejectMemoryBookRequest(string? Reason);
