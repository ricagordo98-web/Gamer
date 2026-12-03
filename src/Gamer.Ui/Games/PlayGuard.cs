using Gamer.Contracts.Games;
using Gamer.Ui.Services;

namespace Gamer.Ui.Games;

public interface IPlayGuard
{
    Task<bool> ConfirmAsync(GameDto game, CancellationToken cancellationToken);
}

public record PlayGuardRequest(GameDto Game, IReadOnlyList<SagaWarning> Warnings);

public class PlayGuard(IGamerApi api) : IPlayGuard
{
    private TaskCompletionSource<bool>? _pending;

    public PlayGuardRequest? Request { get; private set; }

    public event Action? Changed;

    public async Task<bool> ConfirmAsync(GameDto game, CancellationToken cancellationToken)
    {
        IReadOnlyList<SagaWarning> warnings;
        try
        {
            warnings = SagaGuard.Check(await api.GetSagasAsync(cancellationToken), game.Id);
        }
        catch (ApiException)
        {
            return true;
        }

        if (warnings.Count == 0)
        {
            return true;
        }

        if (_pending is not null)
        {
            return false;
        }

        _pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Request = new PlayGuardRequest(game, warnings);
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
