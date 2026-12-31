using Memorial.Api.Modules.Moderation.Application;
using Memorial.Api.Modules.Moderation.Application.Copyright;

namespace Memorial.Api.Infrastructure.Maintenance;

public sealed class MaintenanceBackgroundService(
    IServiceScopeFactory scopeFactory,
    ILogger<MaintenanceBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                using var scope = scopeFactory.CreateScope();
                await RunStepAsync("moratorium-expiry", scope.ServiceProvider, stoppingToken);
                await RunStepAsync("copyright-reinstatement", scope.ServiceProvider, stoppingToken);
                await RunStepAsync("notification-outbox", scope.ServiceProvider, stoppingToken);
                await Task.Delay(TimeSpan.FromSeconds(60), stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task RunStepAsync(string step, IServiceProvider services, CancellationToken stoppingToken)
    {
        try
        {
            switch (step)
            {
                case "moratorium-expiry":
                    await services.GetRequiredService<IMoratoriumExpiryProcessor>().ProcessExpiredAsync(DateTimeOffset.UtcNow, stoppingToken);
                    break;
                case "copyright-reinstatement":
                    await services.GetRequiredService<ICopyrightReinstatementProcessor>().ProcessDueReinstatementsAsync(DateTimeOffset.UtcNow, stoppingToken);
                    break;
                default:
                    await services.GetRequiredService<INotificationOutboxProcessor>().ProcessPendingAsync(50, stoppingToken);
                    break;
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("Maintenance {Step} failed: {ErrorType}", step, exception.GetType().Name);
        }
    }
}
