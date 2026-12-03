using FluentAssertions;
using Gamer.Api.Data;
using Gamer.Api.Domain;
using Gamer.Api.Features.Sagas;
using Gamer.Contracts.Games;
using Gamer.Contracts.Sagas;
using Microsoft.EntityFrameworkCore;

namespace Gamer.Tests.Api;

public sealed class SagaTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private async Task AddGamesAsync(params (string Title, GameStatus Status)[] games)
    {
        await using GamerDbContext db = _database.CreateContext();
        db.Platforms.Add(new Platform { Id = 900, Name = "Test", Family = "PC", Format = PlatformFormat.Digital });
        await db.SaveChangesAsync();
        foreach ((string title, GameStatus status) in games)
        {
            db.Games.Add(new Game { Title = title, PlatformId = 900, Status = status, CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow });
        }

        await db.SaveChangesAsync();
    }

    private async Task<IReadOnlyList<SagaDto>> GetAsync()
    {
        await using GamerDbContext db = _database.CreateContext();
        await SagaSeeder.SeedAsync(db, CancellationToken.None);
        return await new SagaService(db).GetAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Seed_RunTwice_DoesNotDuplicateOrOverwriteEdits()
    {
        await using (GamerDbContext db = _database.CreateContext())
        {
            await SagaSeeder.SeedAsync(db, CancellationToken.None);
            Saga saga = await db.Sagas.Include(s => s.Entries).SingleAsync(s => s.Slug == "resident-evil");
            saga.Entries.Single(e => e.Position == 2).Dependency = SagaDependency.Independent;
            await db.SaveChangesAsync();
        }

        await using (GamerDbContext db = _database.CreateContext())
        {
            int before = await db.Sagas.CountAsync();
            await SagaSeeder.SeedAsync(db, CancellationToken.None);

            (await db.Sagas.CountAsync()).Should().Be(before);
            SagaEntry entry = await db.SagaEntries.SingleAsync(e => e.Title == "Resident Evil 2");
            entry.Dependency.Should().Be(SagaDependency.Independent);
        }
    }

    [Fact]
    public async Task Get_NoSagaGameInLibrary_ReturnsNothing()
    {
        await AddGamesAsync(("Stardew Valley", GameStatus.Backlog));

        (await GetAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Get_OwnedEntries_AreResolvedWithTheirProgress()
    {
        await AddGamesAsync(("Resident Evil", GameStatus.Completed), ("Resident Evil 2 Remake", GameStatus.Playing), ("Resident Evil Village", GameStatus.Backlog));

        SagaDto saga = (await GetAsync()).Should().ContainSingle().Subject;

        saga.Name.Should().Be("Resident Evil");
        saga.Entries.Single(e => e.Position == 1).Completed.Should().BeTrue();
        saga.Entries.Single(e => e.Position == 2).Playing.Should().BeTrue();
        saga.Entries.Single(e => e.Position == 3).GameIds.Should().BeEmpty();
        saga.Entries.Single(e => e.Position == 8).GameIds.Should().HaveCount(1);
    }

    [Fact]
    public async Task Get_SameGameOnTwoPlatforms_CountsAsCompletedWhenAnyCopyIs()
    {
        await AddGamesAsync(("The Witcher 3: Wild Hunt", GameStatus.Backlog), ("The Witcher 3 Wild Hunt - Game of the Year Edition", GameStatus.Completed));

        SagaEntryDto entry = (await GetAsync()).Single().Entries.Single(e => e.Position == 3);

        entry.GameIds.Should().HaveCount(2);
        entry.Completed.Should().BeTrue();
    }

    [Theory]
    [InlineData("Resident Evil 7: Biohazard", 7)]
    [InlineData("Resident Evil 4", 4)]
    [InlineData("Resident Evil Village", 8)]
    [InlineData("Resident Evil 3 Remake", 3)]
    public async Task Get_TitleVariants_MatchTheRightEntry(string title, int position)
    {
        await AddGamesAsync((title, GameStatus.Backlog));

        SagaDto saga = (await GetAsync()).Single();

        saga.Entries.Where(e => e.GameIds.Count > 0).Select(e => e.Position).Should().Equal(position);
    }
}
