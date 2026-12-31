using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Media.Domain;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Media.Application;

public interface IStorageCleanupProcessor
{
    Task<int> ProcessPendingAsync(int batchSize, CancellationToken cancellationToken = default);
}

public sealed class StorageCleanupProcessor(
    MemorialDbContext db,
    IObjectStorage storage,
    ILogger<StorageCleanupProcessor> logger) : IStorageCleanupProcessor
{
    public async Task<int> ProcessPendingAsync(int batchSize, CancellationToken cancellationToken = default)
    {
        if (batchSize is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(batchSize));
        var now = DateTimeOffset.UtcNow;
        var tasks = await db.Set<StorageCleanupTask>()
            .Where(task => task.Status == "pending" && task.NextAttemptAt <= now && task.AttemptCount < 20)
            .OrderBy(task => task.NextAttemptAt).ThenBy(task => task.Id)
            .Take(batchSize).ToListAsync(cancellationToken);
        var completed = 0;
        foreach (var task in tasks)
        {
            try
            {
                await storage.DeleteAsync(task.StorageKey, cancellationToken);
                task.Status = "completed";
                task.CompletedAt = DateTimeOffset.UtcNow;
                task.LastError = null;
                completed++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                task.AttemptCount++;
                task.NextAttemptAt = task.AttemptCount == 1
                    ? DateTimeOffset.UtcNow
                    : DateTimeOffset.UtcNow.AddMinutes(Math.Pow(2, Math.Min(task.AttemptCount, 10)));
                task.LastError = exception.GetType().Name;
                logger.LogWarning("S3 cleanup failed for task {TaskId} with {ExceptionType}", task.Id, exception.GetType().Name);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return completed;
    }
}

public sealed class StorageCleanupBackgroundService(
    IServiceProvider serviceProvider,
    ILogger<StorageCleanupBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = serviceProvider.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IStorageCleanupProcessor>()
                    .ProcessPendingAsync(100, stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Storage cleanup batch failed.");
            }

            await Task.Delay(TimeSpan.FromSeconds(60), stoppingToken);
        }
    }
}
