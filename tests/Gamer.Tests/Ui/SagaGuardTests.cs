using FluentAssertions;
using Gamer.Contracts.Sagas;
using Gamer.Ui.Games;

namespace Gamer.Tests.Ui;

public class SagaGuardTests
{
    private static SagaEntryDto Entry(int position, SagaDependency dependency, int? gameId = null, bool completed = false, bool playing = false) =>
        new(position, $"Game {position}", dependency, gameId is null ? [] : [gameId.Value], completed, playing);

    private static SagaDto Saga(params SagaEntryDto[] entries) => new("saga", "Saga", entries);

    [Fact]
    public void Check_PreviousEntryNotCompleted_WarnsAboutIt()
    {
        SagaDto saga = Saga(Entry(1, SagaDependency.Independent, 10), Entry(2, SagaDependency.Recommended, 20));

        IReadOnlyList<SagaWarning> warnings = SagaGuard.Check([saga], 20);

        warnings.Should().ContainSingle().Which.Should().BeEquivalentTo(new SagaWarning("Saga", "Game 1", SagaDependency.Recommended, true, false));
    }

    [Fact]
    public void Check_PreviousEntryCompleted_NoWarning()
    {
        SagaDto saga = Saga(Entry(1, SagaDependency.Independent, 10, completed: true), Entry(2, SagaDependency.Required, 20));

        SagaGuard.Check([saga], 20).Should().BeEmpty();
    }

    [Fact]
    public void Check_PreviousEntryNotOwned_WarnsAsNotOwned()
    {
        SagaDto saga = Saga(Entry(1, SagaDependency.Independent), Entry(2, SagaDependency.Required, 20));

        SagaGuard.Check([saga], 20).Should().ContainSingle().Which.Owned.Should().BeFalse();
    }

    [Fact]
    public void Check_IndependentEntry_NoWarning()
    {
        SagaDto saga = Saga(Entry(1, SagaDependency.Independent, 10), Entry(2, SagaDependency.Independent, 20));

        SagaGuard.Check([saga], 20).Should().BeEmpty();
    }

    [Fact]
    public void Check_FirstEntry_NoWarning()
    {
        SagaDto saga = Saga(Entry(1, SagaDependency.Required, 10), Entry(2, SagaDependency.Required, 20));

        SagaGuard.Check([saga], 10).Should().BeEmpty();
    }

    [Fact]
    public void Check_GameNotInAnySaga_NoWarning() =>
        SagaGuard.Check([Saga(Entry(1, SagaDependency.Independent, 10))], 99).Should().BeEmpty();
}
