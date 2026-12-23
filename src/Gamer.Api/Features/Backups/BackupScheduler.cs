using Microsoft.Extensions.Options;

namespace Gamer.Api.Features.Backups;

public class BackupScheduler(IBackupService backups, IOptions<BackupOptions> options, ILogger<BackupScheduler> logger) : BackgroundService
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Daily)
        {
            return;
        }

        using PeriodicTimer timer = new(CheckInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await backups.CreateDailyIfDueAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "The daily backup failed.");
            }
        }
    }
}
