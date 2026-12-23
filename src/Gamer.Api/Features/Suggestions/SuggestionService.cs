using Gamer.Api.Data;
using Gamer.Api.Domain;
using Gamer.Api.Features.Library;
using Gamer.Api.Features.Sagas;
using Gamer.Contracts.Games;
using Gamer.Contracts.Suggestions;
using Microsoft.EntityFrameworkCore;

namespace Gamer.Api.Features.Suggestions;

public class SuggestionService(GamerDbContext db, SagaService sagas)
{
    private const int Count = 3;

    public async Task<IReadOnlyList<SuggestionDto>> GetAsync(CancellationToken cancellationToken)
    {
        List<Game> games = await db.Games.AsNoTracking().Include(g => g.Platform).ToListAsync(cancellationToken);
        HashSet<string> playedKeys = [.. games.Where(g => g.Status != GameStatus.Backlog).Select(g => GameTitleKey.Create(g.Title))];
        IEnumerable<Game> backlog = games.Where(g => g.Status == GameStatus.Backlog && !playedKeys.Contains(GameTitleKey.Create(g.Title)));
        List<SteamLibraryItem> steam = await db.SteamLibrary.AsNoTracking().ToListAsync(cancellationToken);
        Dictionary<long, SteamAppInfo> infos = await db.SteamAppInfos.AsNoTracking().ToDictionaryAsync(i => i.AppId, cancellationToken);

        Dictionary<string, SteamLibraryItem> steamByKey = steam
            .GroupBy(i => GameTitleKey.Create(i.Title))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(i => i.PlaytimeMinutes).First());

        IEnumerable<SuggestionCandidate> candidates = backlog.Select(game =>
        {
            steamByKey.TryGetValue(GameTitleKey.Create(game.Title), out SteamLibraryItem? item);
            SteamAppInfo? info = item is not null && infos.TryGetValue(item.AppId, out SteamAppInfo? found) ? found : null;
            return new SuggestionCandidate(
                game.Id,
                game.Title,
                game.Platform.Name,
                game.OnDeck,
                item?.PlaytimeMinutes ?? 0,
                info?.ReviewPercent,
                info?.ReviewCount ?? 0,
                info?.AverageMinutes);
        });

        return SuggestionScorer.Rank(candidates, await sagas.GetAsync(cancellationToken), Count);
    }
}
