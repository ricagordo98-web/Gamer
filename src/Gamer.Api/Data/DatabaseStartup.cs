using Gamer.Api.Features.Backups;
using Gamer.Api.Features.Library;
using Gamer.Api.Features.Sagas;
using Gamer.Contracts.Backups;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Gamer.Api.Data;

public class DatabaseStartup(GamerDbContext db, DatabaseFile file, IBackupService backups, IOptions<BackupOptions> options, ILogger<DatabaseStartup> logger)
{
    public const string ErrorFileName = "startup-error.log";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        string errorFile = Path.Combine(file.Folder, ErrorFileName);
        try
        {
            await BackupAsync(cancellationToken);
            await db.Database.MigrateAsync(cancellationToken);
            await LibraryMaintenance.TidyAsync(db, cancellationToken);
            await SagaSeeder.SeedAsync(db, cancellationToken);
            File.Delete(errorFile);
        }
        catch (Exception exception)
        {
            await File.WriteAllTextAsync(errorFile, exception.ToString(), CancellationToken.None);
            throw;
        }
    }

    private async Task BackupAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(file.FullPath) || !(await db.Database.GetAppliedMigrationsAsync(cancellationToken)).Any())
        {
            return;
        }

        if ((await db.Database.GetPendingMigrationsAsync(cancellationToken)).Any())
        {
            await backups.CreateAsync(BackupKind.BeforeMigration, cancellationToken);
            return;
        }

        if (!options.Value.Daily)
        {
            return;
        }

        try
        {
            await backups.CreateDailyIfDueAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "The daily backup failed.");
        }
    }
}
