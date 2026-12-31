namespace Memorial.Api.Modules.Identity.Application;

public sealed class SessionIdAccessor
{
    public Guid? SessionId { get; set; }
    public bool MfaVerified { get; set; }
}
