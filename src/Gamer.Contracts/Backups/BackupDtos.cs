namespace Gamer.Contracts.Backups;

public enum BackupKind
{
    Daily,
    Manual,
    BeforeMigration,
    BeforeRestore,
}

public record BackupDto(string Id, BackupKind Kind, DateTimeOffset CreatedAt, long SizeBytes, int? Games, int ChangedGames);

public record BackupListDto(IReadOnlyList<BackupDto> Items, int CurrentGames, string Folder);
