using Gamer.Contracts.Games;
using Gamer.Ui.Services;

namespace Gamer.Ui.Games;

public interface IPlayGuard
{
    Task<bool> ConfirmAsync(GameDto game, IReadOnlyList<GameDto> playing, CancellationToken cancellationToken);
}

public record PlayGuardRequest(GameDto Game, IReadOnlyList<SagaWarning> Warnings, IReadOnlyList<GameDto> OverLimit, int Limit);

public class PlayGuard(IGamerApi api, PlayPreferences preferences) : IPlayGuard
{
    private TaskCompletionSource<bool>? _pending;

    public PlayGuardRequest? Request { get; private set; }

    public event Action? Changed;

    public async Task<bool> ConfirmAsync(GameDto game, IReadOnlyList<GameDto> playing, CancellationToken cancellationToken)
    {
        await preferences.EnsureLoadedAsync();
        int limit = preferences.MaxPlaying;
        List<GameDto> others = [.. playing.Where(g => g.Id != game.Id)];
        IReadOnlyList<GameDto> overLimit = limit > 0 && others.Count >= limit ? others : [];

        IReadOnlyList<SagaWarning> warnings;
        try
        {
            warnings = SagaGuard.Check(await api.GetSagasAsync(cancellationToken), game.Id);
        }
        catch (ApiException)
        {
            warnings = [];
        }

        if (warnings.Count == 0 && overLimit.Count == 0)
        {
            return true;
        }

        if (_pending is not null)
        {
            return false;
        }

        _pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Request = new PlayGuardRequest(game, warnings, overLimit, limit);
        Changed?.Invoke();
        return await _pending.Task;
    }

    public void Resolve(bool proceed)
    {
        TaskCompletionSource<bool>? pending = _pending;
        _pending = null;
        Request = null;
        Changed?.Invoke();
        pending?.TrySetResult(proceed);
    }
}
