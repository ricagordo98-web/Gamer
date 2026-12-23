using System.Globalization;
using System.Text.RegularExpressions;
using Gamer.Contracts.Backups;

namespace Gamer.Api.Features.Backups;

public sealed partial record BackupFile(string FullPath, BackupKind Kind, DateTimeOffset CreatedAt)
{
    private const string TimestampFormat = "yyyyMMdd-HHmmssfff";

    public string Id => Path.GetFileName(FullPath);

    public bool IsSafetyCopy => Kind is BackupKind.BeforeMigration or BackupKind.BeforeRestore;

    public static BackupFile Create(string directory, BackupKind kind, DateTimeOffset createdAt)
    {
        string timestamp = createdAt.UtcDateTime.ToString(TimestampFormat, CultureInfo.InvariantCulture);
        return new BackupFile(Path.Combine(directory, $"gamer-{timestamp}-{kind}.db"), kind, createdAt);
    }

    public static BackupFile? TryParse(string path)
    {
        Match match = NamePattern().Match(Path.GetFileName(path));
        return match.Success
            && Enum.TryParse(match.Groups["kind"].Value, out BackupKind kind)
            && DateTimeOffset.TryParseExact(match.Groups["at"].Value, TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset createdAt)
                ? new BackupFile(path, kind, createdAt)
                : null;
    }

    [GeneratedRegex(@"^gamer-(?<at>\d{8}-\d{9})-(?<kind>[A-Za-z]+)\.db$")]
    private static partial Regex NamePattern();
}
