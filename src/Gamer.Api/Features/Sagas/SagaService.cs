using Gamer.Api.Data;
using Gamer.Api.Domain;
using Gamer.Api.Features.Library;
using Gamer.Contracts.Games;
using Gamer.Contracts.Sagas;
using Microsoft.EntityFrameworkCore;

namespace Gamer.Api.Features.Sagas;

public class SagaService(GamerDbContext db)
{
    public async Task<IReadOnlyList<SagaDto>> GetAsync(CancellationToken cancellationToken)
    {
        List<(int Id, string Title, GameStatus Status)> games = (await db.Games
            .AsNoTracking()
            .Select(g => new { g.Id, g.Title, g.Status })
            .ToListAsync(cancellationToken))
            .Select(g => (g.Id, g.Title, g.Status))
            .ToList();

        ILookup<string, (int Id, string Title, GameStatus Status)> byKey = games.ToLookup(g => GameTitleKey.Create(g.Title));
        List<Saga> sagas = await db.Sagas.AsNoTracking().Include(s => s.Entries).OrderBy(s => s.Name).ToListAsync(cancellationToken);

        List<SagaDto> result = [];
        foreach (Saga saga in sagas)
        {
            List<SagaEntryDto> entries = [.. saga.Entries.OrderBy(e => e.Position).Select(entry => Resolve(entry, byKey))];
            if (entries.Any(e => e.GameIds.Count > 0))
            {
                result.Add(new SagaDto(saga.Slug, saga.Name, entries));
            }
        }

        return result;
    }

    private static SagaEntryDto Resolve(SagaEntry entry, ILookup<string, (int Id, string Title, GameStatus Status)> byKey)
    {
        HashSet<string> keys = [GameTitleKey.Create(entry.Title)];
        foreach (string alias in entry.Aliases.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            keys.Add(GameTitleKey.Create(alias));
        }

        List<(int Id, string Title, GameStatus Status)> matches = [.. keys.SelectMany(key => byKey[key]).DistinctBy(g => g.Id)];
        return new SagaEntryDto(
            entry.Position,
            entry.Title,
            entry.Dependency,
            [.. matches.Select(g => g.Id)],
            matches.Any(g => g.Status == GameStatus.Completed),
            matches.Any(g => g.Status == GameStatus.Playing));
    }
}
