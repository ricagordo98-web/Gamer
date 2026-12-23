using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Gamer.Tests.Api;

public sealed class GamerApiFactory : WebApplicationFactory<Program>
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"gamer-tests-{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Gamer", $"Data Source={Path.Combine(_folder, "gamer.db")}");
        builder.UseSetting("Auth:Username", "tester");
        builder.UseSetting("Auth:Password", "secret");
        builder.UseSetting("Auth:MaxAttemptsPerMinute", "1000");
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
