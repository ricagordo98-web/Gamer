using FluentAssertions;
using Gamer.Api.Data;
using Gamer.Api.Domain;
using Gamer.Api.Features.Sagas;
using Gamer.Api.Features.Suggestions;
using Gamer.Contracts.Games;
using Gamer.Contracts.Sagas;
using Gamer.Contracts.Suggestions;

namespace Gamer.Tests.Api;

public class SuggestionTests
{
    private static SuggestionCandidate Candidate(int id, string title, int playtime = 0, int? percent = null, int reviews = 0, int? average = null, bool deck = false) =>
        new(id, title, "Steam", deck, playtime, percent, reviews, average);

    private static SagaEntryDto Entry(int position, SagaDependency dependency, int? gameId = null, bool completed = false) =>
        new(position, $"Game {position}", dependency, gameId is null ? [] : [gameId.Value], completed, false);

    [Fact]
    public void Rank_NoSignals_SuggestsNothing() =>
        SuggestionScorer.Rank([Candidate(1, "Plain")], [], 3).Should().BeEmpty();

    [Fact]
    public void Rank_NextGameOfAFinishedSaga_ComesFirstWithTheReason()
    {
        SagaDto saga = new("s", "Saga", [Entry(1, SagaDependency.Independent, 10, completed: true), Entry(2, SagaDependency.Recommended, 20)]);

        IReadOnlyList<SuggestionDto> result = SuggestionScorer.Rank([Candidate(1, "Rated", percent: 90, reviews: 500), Candidate(20, "Game 2")], [saga], 3);

        result[0].GameId.Should().Be(20);
        result[0].Reasons.Should().ContainSingle().Which.Should().Contain("Continua a saga Saga").And.Contain("Game 1");
    }

    [Fact]
    public void Rank_PredecessorNotFinished_ExcludesTheGame()
    {
        SagaDto saga = new("s", "Saga", [Entry(1, SagaDependency.Independent, 10), Entry(2, SagaDependency.Required, 20)]);

        SuggestionScorer.Rank([Candidate(20, "Game 2", playtime: 600)], [saga], 3).Should().BeEmpty();
    }

    [Fact]
    public void Rank_StartedOnSteam_IsSuggestedAndShortGameBonusSkipped()
    {
        IReadOnlyList<SuggestionDto> result = SuggestionScorer.Rank([Candidate(1, "Half done", playtime: 150, average: 300)], [], 3);

        result.Should().ContainSingle();
        result[0].Reasons.Should().ContainSingle().Which.Should().Contain("2,5 h");
    }

    [Fact]
    public void Rank_SameGameOnTwoPlatforms_AppearsOnce() =>
        SuggestionScorer.Rank([Candidate(1, "Portal 2", percent: 95, reviews: 900), Candidate(2, "Portal 2", percent: 95, reviews: 900)], [], 3).Should().ContainSingle();

    [Fact]
    public void Rank_ReturnsOnlyTheRequestedCount() =>
        SuggestionScorer.Rank(Enumerable.Range(1, 6).Select(i => Candidate(i, $"Game {i}", deck: true)), [], 3).Should().HaveCount(3);

    [Theory]
    [InlineData(GameStatus.Completed)]
    [InlineData(GameStatus.Playing)]
    public async Task Get_SameGamePlayedOnAnotherPlatform_IsNotSuggested(GameStatus playedStatus)
    {
        IReadOnlyList<SuggestionDto> result = await GetAsync("Area 51", "Area 51 (Europe)", playedStatus);

        result.Select(s => s.Title).Should().Equal("Other");
    }

    [Theory]
    [InlineData(GameStatus.Completed)]
    [InlineData(GameStatus.Playing)]
    public async Task Get_SagaGamePlayedUnderAnotherName_IsNotSuggested(GameStatus playedStatus)
    {
        IReadOnlyList<SuggestionDto> result = await GetAsync("Resident Evil 7 Biohazard", "Resident Evil 7", playedStatus);

        result.Select(s => s.Title).Should().Equal("Other");
    }

    [Fact]
    public async Task Get_SameGameUnplayedOnAnotherPlatform_IsStillSuggested()
    {
        IReadOnlyList<SuggestionDto> result = await GetAsync("Area 51", "Area 51", GameStatus.Backlog);

        result.Select(s => s.Title).Should().Equal("Area 51", "Other");
    }

    private static async Task<IReadOnlyList<SuggestionDto>> GetAsync(string backlogTitle, string otherPlatformTitle, GameStatus otherPlatformStatus)
    {
        using TestDatabase database = new();
        await using GamerDbContext db = database.CreateContext();
        db.Platforms.AddRange(
            new Platform { Id = 900, Name = "First", Family = "PC", Format = PlatformFormat.Digital },
            new Platform { Id = 901, Name = "Second", Family = "PC", Format = PlatformFormat.Digital });
        db.Games.AddRange(
            new Game { Title = backlogTitle, PlatformId = 900, OnDeck = true },
            new Game { Title = "Other", PlatformId = 900, OnDeck = true },
            new Game { Title = otherPlatformTitle, PlatformId = 901, Status = otherPlatformStatus });
        await db.SaveChangesAsync();
        await SagaSeeder.SeedAsync(db, CancellationToken.None);

        return await new SuggestionService(db, new SagaService(db)).GetAsync(CancellationToken.None);
    }
}
