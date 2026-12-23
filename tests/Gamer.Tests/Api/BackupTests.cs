using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Gamer.Api.Data;
using Gamer.Api.Features.Backups;
using Gamer.Contracts.Auth;
using Gamer.Contracts.Backups;
using Gamer.Contracts.Games;
using Gamer.Contracts.Sagas;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gamer.Tests.Api;

public sealed class BackupTests : IDisposable
{
    private const int Platform = 12;
    private const string BeforeSagas = "20261113102259_AddSteamPriceTracking";
    private const int MigrationsBeforeSagas = 7;

    private readonly GamerApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private async Task<HttpClient> CreateClientAsync(WebApplicationFactory<Program>? factory = null)
    {
        HttpClient client = (factory ?? _factory).CreateClient();
        HttpResponseMessage response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("tester", "secret"));
        LoginResponse? login = await response.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        return client;
    }

    private static async Task AddGameAsync(HttpClient client, string title) =>
        (await client.PostAsJsonAsync("/api/games", new GameRequest(title, Platform, GameStatus.Backlog, false, null, null))).EnsureSuccessStatusCode();

    private static async Task<BackupListDto> CreateBackupAsync(HttpClient client) =>
        (await (await client.PostAsync("/api/backups", null)).Content.ReadFromJsonAsync<BackupListDto>())!;

    private static async Task<BackupListDto> ListAsync(HttpClient client) => (await client.GetFromJsonAsync<BackupListDto>("/api/backups"))!;

    private static async Task<List<string>> TitlesAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<List<GameDto>>("/api/games"))!.Select(g => g.Title).ToList();

    private string WriteFile(string content, string timestamp, BackupKind kind = BackupKind.Manual)
    {
        Directory.CreateDirectory(_factory.BackupFolder);
        string id = $"gamer-{timestamp}-{kind}.db";
        File.WriteAllText(Path.Combine(_factory.BackupFolder, id), content);
        return id;
    }

    private static async Task CreateOldDatabaseAsync(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using GamerDbContext db = new(new DbContextOptionsBuilder<GamerDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options);
        await db.GetService<IMigrator>().MigrateAsync(BeforeSagas);
        db.Games.Add(new Gamer.Api.Domain.Game { Title = "Old game", PlatformId = Platform });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Backups_Unauthenticated_ReturnsUnauthorized()
    {
        HttpClient client = _factory.CreateClient();

        (await client.GetAsync("/api/backups")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await client.PostAsync("/api/backups/x/restore", null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await client.GetAsync("/api/backups/x/file")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Create_DataStillInWal_IsIncludedInTheCopy()
    {
        HttpClient client = await CreateClientAsync();
        await AddGameAsync(client, "Hades");
        new FileInfo($"{_factory.DatabasePath}-wal").Length.Should().BePositive();

        BackupListDto list = await CreateBackupAsync(client);

        BackupDto backup = list.Items.Should().ContainSingle().Subject;
        backup.Kind.Should().Be(BackupKind.Manual);
        backup.Games.Should().Be(1);
        backup.ChangedGames.Should().Be(0);
        list.CurrentGames.Should().Be(1);
        Directory.GetFiles(_factory.BackupFolder).Should().ContainSingle();
    }

    [Fact]
    public async Task Create_ManyCopies_KeepsTheNewestAndSparesSafetyCopies()
    {
        for (int day = 1; day <= 12; day++)
        {
            WriteFile("x", $"202001{day:00}-000000000");
        }

        string safety = WriteFile("x", "20190101-000000000", BackupKind.BeforeMigration);
        HttpClient client = await CreateClientAsync();

        BackupListDto list = await CreateBackupAsync(client);

        list.Items.Should().HaveCount(BackupService.RoutineCopies + 1);
        list.Items.Select(i => i.Id).Should().Contain([safety, "gamer-20200112-000000000-Manual.db"]).And.NotContain("gamer-20200103-000000000-Manual.db");
    }

    [Fact]
    public async Task Restore_ExistingCopy_BringsDataBackAndSavesCurrentState()
    {
        HttpClient client = await CreateClientAsync();
        await AddGameAsync(client, "Hades");
        string id = (await CreateBackupAsync(client)).Items[0].Id;
        await AddGameAsync(client, "Celeste");
        (await ListAsync(client)).Items[0].ChangedGames.Should().Be(1);

        HttpResponseMessage response = await client.PostAsync($"/api/backups/{id}/restore", null);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await TitlesAsync(client)).Should().Equal("Hades");
        BackupDto safety = (await ListAsync(client)).Items.Single(i => i.Kind == BackupKind.BeforeRestore);
        safety.Games.Should().Be(2);

        (await client.PostAsync($"/api/backups/{safety.Id}/restore", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await TitlesAsync(client)).Should().Equal("Celeste", "Hades");
        await AddGameAsync(client, "Tunic");
        (await TitlesAsync(client)).Should().HaveCount(3);
    }

    [Fact]
    public async Task Restore_CopyWithOlderSchema_IsMigrated()
    {
        string id = $"gamer-20200101-000000000-{BackupKind.Manual}.db";
        await CreateOldDatabaseAsync(Path.Combine(_factory.BackupFolder, id));
        HttpClient client = await CreateClientAsync();

        HttpResponseMessage response = await client.PostAsync($"/api/backups/{id}/restore", null);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await TitlesAsync(client)).Should().Equal("Old game");
        (await client.GetFromJsonAsync<List<SagaDto>>("/api/sagas")).Should().NotBeNull();
    }

    [Fact]
    public async Task Restore_CorruptedCopy_IsRejectedAndKeepsData()
    {
        string id = WriteFile(new string('x', 5000), "20200101-000000000");
        HttpClient client = await CreateClientAsync();
        await AddGameAsync(client, "Hades");

        HttpResponseMessage response = await client.PostAsync($"/api/backups/{id}/restore", null);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("danificada");
        (await TitlesAsync(client)).Should().Equal("Hades");
        (await ListAsync(client)).Items.Single().Games.Should().BeNull();
    }

    [Fact]
    public async Task Restore_CopyFromNewerVersion_IsRejected()
    {
        HttpClient client = await CreateClientAsync();
        string id = (await CreateBackupAsync(client)).Items[0].Id;
        await using (SqliteConnection connection = new($"Data Source={Path.Combine(_factory.BackupFolder, id)};Pooling=False"))
        {
            await connection.OpenAsync();
            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "INSERT INTO __EFMigrationsHistory VALUES ('29990101000000_Future', '99.0.0')";
            await command.ExecuteNonQueryAsync();
        }

        HttpResponseMessage response = await client.PostAsync($"/api/backups/{id}/restore", null);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("mais recente");
    }

    [Theory]
    [InlineData("missing.db")]
    [InlineData("..%2Fgamer.db")]
    public async Task Backup_UnknownId_ReturnsNotFound(string id)
    {
        HttpClient client = await CreateClientAsync();

        (await client.PostAsync($"/api/backups/{id}/restore", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.GetAsync($"/api/backups/{id}/file")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Download_ExistingCopy_ReturnsTheFile()
    {
        HttpClient client = await CreateClientAsync();
        BackupDto backup = (await CreateBackupAsync(client)).Items[0];

        byte[] content = await client.GetByteArrayAsync($"/api/backups/{backup.Id}/file");

        content.LongLength.Should().Be(backup.SizeBytes);
    }

    [Fact]
    public async Task Startup_PendingMigrations_BacksUpFirst()
    {
        await CreateOldDatabaseAsync(_factory.DatabasePath);

        HttpClient client = await CreateClientAsync();

        BackupDto backup = (await ListAsync(client)).Items.Should().ContainSingle().Subject;
        backup.Kind.Should().Be(BackupKind.BeforeMigration);
        backup.Games.Should().Be(1);
        SqliteCopier.Migrations(Path.Combine(_factory.BackupFolder, backup.Id)).Should().HaveCount(MigrationsBeforeSagas);
    }

    [Fact]
    public async Task Startup_BackupBeforeMigrationFails_DoesNotMigrateAndLogsTheError()
    {
        await CreateOldDatabaseAsync(_factory.DatabasePath);
        await File.WriteAllTextAsync(_factory.BackupFolder, "a file where the folder should be");

        Action start = () => _factory.CreateClient();

        start.Should().Throw<Exception>();
        SqliteCopier.Migrations(_factory.DatabasePath).Should().HaveCount(MigrationsBeforeSagas);
        File.Exists(Path.Combine(Path.GetDirectoryName(_factory.DatabasePath)!, DatabaseStartup.ErrorFileName)).Should().BeTrue();
    }

    [Fact]
    public async Task Startup_DailyBackup_IsMadeOnlyWhenDue()
    {
        _factory.CreateClient().Dispose();
        WebApplicationFactory<Program> CreateDaily() => _factory.WithWebHostBuilder(builder => builder.UseSetting("Backups:Daily", "true"));

        await CreateClientAsync(CreateDaily());
        HttpClient client = await CreateClientAsync(CreateDaily());

        (await ListAsync(client)).Items.Should().ContainSingle().Which.Kind.Should().Be(BackupKind.Daily);
    }
}
