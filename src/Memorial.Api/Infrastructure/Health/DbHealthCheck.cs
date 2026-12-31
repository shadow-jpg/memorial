using Memorial.Api.Infrastructure.Persistence;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Memorial.Api.Infrastructure.Health;

public sealed class DbHealthCheck(MemorialDbContext dbContext) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var canConnect = await dbContext.Database.CanConnectAsync(cancellationToken);
        return canConnect
            ? HealthCheckResult.Healthy("PostgreSQL is available.")
            : HealthCheckResult.Unhealthy("PostgreSQL is unavailable.");
    }
}
