using Gamer.Api.Data;
using Gamer.Api.Features.Deals;
using Gamer.Api.Features.Sagas;
using Gamer.Api.Features.Stats;
using Gamer.Contracts.Backups;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Gamer.Api.Features.Backups;

public class BackupException(string message, bool isBusy = false) : Exception(message)
{
    public bool IsBusy { get; } = isBusy;
}

public interface IBackupService
{
    Task<BackupListDto> ListAsync(CancellationToken cancellationToken);
    Task CreateAsync(BackupKind kind, CancellationToken cancellationToken);
    Task<bool> CreateDailyIfDueAsync(CancellationToken cancellationToken);
    Task<bool> RestoreAsync(string id, CancellationToken cancellationToken);
    BackupFile? Find(string id);
}

public sealed class BackupService(
    IOptions<BackupOptions> options,
    DatabaseFile database,
    IServiceScopeFactory scopes,
    RefreshCoordinator refresh,
    SteamEnrichmentRunner enrichment,
    TimeProvider clock,
    ILogger<BackupService> logger) : IBackupService
{
    public const int RoutineCopies = 10;
    public const int SafetyCopies = 5;

    private const string DamagedMessage = "Esta cópia está danificada e não pode ser restaurada.";

    private static readonly TimeSpan DailyInterval = TimeSpan.FromHours(24);

    private readonly string _directory = options.Value.ResolveDirectory();
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<BackupListDto> ListAsync(CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        GamerDbContext db = scope.ServiceProvider.GetRequiredService<GamerDbContext>();
        List<DateTimeOffset> updates = await db.Games.AsNoTracking().Select(g => g.UpdatedAt).ToListAsync(cancellationToken);

        List<BackupDto> items = [.. Files().Select(file => new BackupDto(
            file.Id,
            file.Kind,
            file.CreatedAt,
            new FileInfo(file.FullPath).Length,
            CountGames(file),
            updates.Count(at => at > file.CreatedAt)))];
        return new BackupListDto(items, updates.Count, _directory);
    }

    public BackupFile? Find(string id) => Files().FirstOrDefault(f => f.Id == id);

    public async Task CreateAsync(BackupKind kind, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            Export(kind);
            Prune();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> CreateDailyIfDueAsync(CancellationToken cancellationToken)
    {
        BackupFile? latest = Files().FirstOrDefault(f => f.Kind != BackupKind.BeforeRestore);
        if (latest is not null && clock.GetUtcNow() - latest.CreatedAt < DailyInterval)
        {
            return false;
        }

        await CreateAsync(BackupKind.Daily, cancellationToken);
        return true;
    }

    public async Task<bool> RestoreAsync(string id, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (Find(id) is not { } backup)
            {
                return false;
            }

            if (refresh.Status.Running || enrichment.Status.Running)
            {
                throw new BackupException("Os preços estão a ser atualizados. Espera que termine e tenta de novo.", true);
            }

            await using AsyncServiceScope scope = scopes.CreateAsyncScope();
            GamerDbContext db = scope.ServiceProvider.GetRequiredService<GamerDbContext>();
            EnsureUsable(backup, db);
            await ReplaceDataAsync(backup, db);
            Prune();
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task ReplaceDataAsync(BackupFile backup, GamerDbContext db)
    {
        BackupFile current = Export(BackupKind.BeforeRestore);
        try
        {
            SqliteCopier.Import(backup.FullPath, database.FullPath);
            await db.Database.MigrateAsync(CancellationToken.None);
            await SagaSeeder.SeedAsync(db, CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Restoring {Backup} failed; putting the previous data back.", backup.Id);
            SqliteCopier.Import(current.FullPath, database.FullPath);
            throw new BackupException("Não foi possível restaurar esta cópia. Os teus dados ficaram como estavam.");
        }
    }

    private static void EnsureUsable(BackupFile backup, GamerDbContext db)
    {
        IReadOnlyList<string> migrations;
        try
        {
            if (!SqliteCopier.IsHealthy(backup.FullPath))
            {
                throw new BackupException(DamagedMessage);
            }

            migrations = SqliteCopier.Migrations(backup.FullPath);
        }
        catch (SqliteException)
        {
            throw new BackupException(DamagedMessage);
        }

        if (migrations.Except(db.Database.GetMigrations()).Any())
        {
            throw new BackupException("Esta cópia é de uma versão mais recente do Gamer. Atualiza a app antes de a restaurar.");
        }
    }

    private BackupFile Export(BackupKind kind)
    {
        Directory.CreateDirectory(_directory);
        BackupFile file = BackupFile.Create(_directory, kind, clock.GetUtcNow());
        SqliteCopier.Export(database.FullPath, file.FullPath);
        return file;
    }

    private void Prune()
    {
        List<BackupFile> files = Files();
        IEnumerable<BackupFile> expired = files.Where(f => !f.IsSafetyCopy).Skip(RoutineCopies)
            .Concat(files.Where(f => f.IsSafetyCopy).Skip(SafetyCopies));

        foreach (BackupFile file in expired)
        {
            try
            {
                File.Delete(file.FullPath);
            }
            catch (IOException exception)
            {
                logger.LogWarning(exception, "Could not delete the old backup {Backup}.", file.Id);
            }
        }
    }

    private List<BackupFile> Files() =>
        Directory.Exists(_directory)
            ? [.. Directory.EnumerateFiles(_directory, "gamer-*.db").Select(BackupFile.TryParse).OfType<BackupFile>().OrderByDescending(f => f.CreatedAt)]
            : [];

    private int? CountGames(BackupFile file)
    {
        try
        {
            return SqliteCopier.CountGames(file.FullPath);
        }
        catch (SqliteException exception)
        {
            logger.LogWarning(exception, "The backup {Backup} cannot be read.", file.Id);
            return null;
        }
    }
}
