using FluentAssertions;
using Gamer.Contracts.Games;
using Gamer.Contracts.Sagas;
using Gamer.Ui.Games;
using Gamer.Ui.Services;
using NSubstitute;

namespace Gamer.Tests.Ui;

public class PlayGuardTests
{
    private static GameDto Game(int id, string title, GameStatus status = GameStatus.Backlog) =>
        new(id, title, 1, "PC", "PC", PlatformFormat.Digital, status, false, null, null);

    private readonly IGamerApi _api = Substitute.For<IGamerApi>();
    private readonly IKeyValueStore _store = Substitute.For<IKeyValueStore>();

    private PlayGuard CreateGuard(string? savedLimit = null)
    {
        _store.GetAsync(StorageKeys.MaxPlaying).Returns(new ValueTask<string?>(savedLimit));
        _api.GetSagasAsync(Arg.Any<CancellationToken>()).Returns([]);
        return new PlayGuard(_api, new PlayPreferences(_store));
    }

    [Fact]
    public async Task Confirm_UnderTheLimitAndNoSaga_ProceedsWithoutAsking()
    {
        PlayGuard guard = CreateGuard();

        bool result = await guard.ConfirmAsync(Game(1, "A"), [Game(2, "B", GameStatus.Playing)], CancellationToken.None);

        result.Should().BeTrue();
        guard.Request.Should().BeNull();
    }

    [Fact]
    public async Task Confirm_AtTheLimit_AsksAndWaitsForTheAnswer()
    {
        PlayGuard guard = CreateGuard();
        GameDto[] playing = [Game(2, "B", GameStatus.Playing), Game(3, "C", GameStatus.Playing)];

        Task<bool> pending = guard.ConfirmAsync(Game(1, "A"), playing, CancellationToken.None);

        guard.Request.Should().NotBeNull();
        guard.Request!.OverLimit.Should().HaveCount(2);
        guard.Request.Limit.Should().Be(2);
        guard.Resolve(true);
        (await pending).Should().BeTrue();
    }

    [Fact]
    public async Task Confirm_Cancelled_ReturnsFalse()
    {
        PlayGuard guard = CreateGuard();
        GameDto[] playing = [Game(2, "B", GameStatus.Playing), Game(3, "C", GameStatus.Playing)];

        Task<bool> pending = guard.ConfirmAsync(Game(1, "A"), playing, CancellationToken.None);
        guard.Resolve(false);

        (await pending).Should().BeFalse();
    }

    [Fact]
    public async Task Confirm_LimitZero_NeverAsksAboutTheLimit()
    {
        PlayGuard guard = CreateGuard("0");
        GameDto[] playing = [Game(2, "B", GameStatus.Playing), Game(3, "C", GameStatus.Playing), Game(4, "D", GameStatus.Playing)];

        (await guard.ConfirmAsync(Game(1, "A"), playing, CancellationToken.None)).Should().BeTrue();
    }

    [Fact]
    public async Task Confirm_UnfinishedPredecessor_Asks()
    {
        PlayGuard guard = CreateGuard();
        SagaEntryDto first = new(1, "One", SagaDependency.Independent, [5], false, false);
        SagaEntryDto second = new(2, "Two", SagaDependency.Required, [1], false, false);
        _api.GetSagasAsync(Arg.Any<CancellationToken>()).Returns([new SagaDto("s", "Saga", [first, second])]);

        Task<bool> pending = guard.ConfirmAsync(Game(1, "Two"), [], CancellationToken.None);

        guard.Request!.Warnings.Should().ContainSingle();
        guard.Resolve(false);
        await pending;
    }
}
