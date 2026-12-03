using Gamer.Contracts.Sagas;

namespace Gamer.Ui.Games;

public record SagaWarning(string SagaName, string Title, SagaDependency Dependency, bool Owned, bool Playing);

public static class SagaGuard
{
    public static IReadOnlyList<SagaWarning> Check(IEnumerable<SagaDto> sagas, int gameId)
    {
        List<SagaWarning> warnings = [];
        foreach (SagaDto saga in sagas)
        {
            SagaEntryDto? current = saga.Entries.FirstOrDefault(e => e.GameIds.Contains(gameId));
            if (current is null || current.Dependency == SagaDependency.Independent)
            {
                continue;
            }

            warnings.AddRange(saga.Entries
                .Where(e => e.Position < current.Position && !e.Completed)
                .Select(e => new SagaWarning(saga.Name, e.Title, current.Dependency, e.GameIds.Count > 0, e.Playing)));
        }

        return warnings;
    }
}
