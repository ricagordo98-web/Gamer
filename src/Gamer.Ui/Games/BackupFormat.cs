using System.Globalization;
using Gamer.Contracts.Backups;

namespace Gamer.Ui.Games;

public static class BackupFormat
{
    private const double BytesPerMegabyte = 1024 * 1024;

    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-PT");

    public static string Label(BackupKind kind) => kind switch
    {
        BackupKind.Daily => "Automática",
        BackupKind.Manual => "Manual",
        BackupKind.BeforeMigration => "Antes de atualizar a app",
        _ => "Antes de restaurar",
    };

    public static string Size(long bytes) => $"{Math.Max(0.1, bytes / BytesPerMegabyte).ToString("0.0", Portuguese)} MB";

    public static string Games(int count) => count == 1 ? "1 jogo" : $"{count} jogos";

    public static string When(DateTimeOffset at, DateTimeOffset now)
    {
        DateTimeOffset local = at.ToLocalTime();
        int days = (now.ToLocalTime().Date - local.Date).Days;
        string day = days switch
        {
            0 => "Hoje",
            1 => "Ontem",
            _ => local.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
        };
        return $"{day} às {local.ToString("HH:mm", CultureInfo.InvariantCulture)}";
    }
}
