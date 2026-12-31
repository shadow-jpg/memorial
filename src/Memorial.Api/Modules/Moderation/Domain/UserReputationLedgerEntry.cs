namespace Memorial.Api.Modules.Moderation.Domain;

public sealed class UserReputationLedgerEntry
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string SourceKind { get; set; } = string.Empty;
    public Guid SourceRecordId { get; set; }
    public int Delta { get; set; }
    public bool Reversed { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}
