using System.Threading.RateLimiting;

namespace Memorial.Api.Infrastructure.Security;

public sealed class AuthAccountRateLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<string> _limiter;

    public AuthAccountRateLimiter(int permitLimit, TimeSpan window)
    {
        Window = window;
        _limiter = PartitionedRateLimiter.Create<string, string>(key => RateLimitPartition.GetFixedWindowLimiter(
            key,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    }

    public TimeSpan Window { get; }

    public RateLimitLease AttemptAcquire(string key)
    {
        return _limiter.AttemptAcquire(key);
    }

    public void Dispose()
    {
        _limiter.Dispose();
    }
}
