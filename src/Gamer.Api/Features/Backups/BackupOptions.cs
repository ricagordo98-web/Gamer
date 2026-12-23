namespace Gamer.Api.Features.Backups;

public class BackupOptions
{
    public const string SectionName = "Backups";

#if DEBUG
    private const string AppFolder = "Gamer-Debug";
#else
    private const string AppFolder = "Gamer";
#endif

    public string Directory { get; init; } = string.Empty;

    public bool Daily { get; init; } = true;

    public string ResolveDirectory() =>
        string.IsNullOrWhiteSpace(Directory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppFolder, "Backups")
            : Path.GetFullPath(Environment.ExpandEnvironmentVariables(Directory), AppContext.BaseDirectory);
}
