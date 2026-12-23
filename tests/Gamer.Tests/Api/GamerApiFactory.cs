using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Gamer.Tests.Api;

public sealed class GamerApiFactory : WebApplicationFactory<Program>
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"gamer-tests-{Guid.NewGuid():N}");

    public string DatabasePath => Path.Combine(_folder, "gamer.db");

    public string BackupFolder => Path.Combine(_folder, "backups");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Gamer", $"Data Source={DatabasePath}");
        builder.UseSetting("Auth:Username", "tester");
        builder.UseSetting("Auth:Password", "secret");
        builder.UseSetting("Auth:MaxAttemptsPerMinute", "1000");
        builder.UseSetting("Backups:Directory", BackupFolder);
        builder.UseSetting("Backups:Daily", "false");
        builder.UseSetting("Deals:BackgroundRefresh", "false");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_folder, true);
        }
        catch (IOException)
        {
        }
    }
}
