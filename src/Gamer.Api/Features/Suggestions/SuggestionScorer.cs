using System.Globalization;
using Gamer.Api.Features.Library;
using Gamer.Contracts.Sagas;
using Gamer.Contracts.Suggestions;

namespace Gamer.Api.Features.Suggestions;

public record SuggestionCandidate(
    int GameId,
    string Title,
    string PlatformName,
    bool OnDeck,
    int PlaytimeMinutes,
    int? ReviewPercent,
    int ReviewCount,
    int? AverageMinutes);

public static class SuggestionScorer
{
    private const int ContinuesSagaPoints = 40;
    private const int StartsSagaPoints = 10;
    private const int StartedOnSteamPoints = 25;
    private const int TopRatedPoints = 15;
    private const int GoodRatedPoints = 8;
    private const int ShortGamePoints = 10;
    private const int OnDeckPoints = 5;
    private const int TopRatedPercent = 85;
    private const int GoodRatedPercent = 75;
    private const int MinReviews = 100;
    private const int ShortGameMinutes = 360;

    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-PT");

    public static IReadOnlyList<SuggestionDto> Rank(IEnumerable<SuggestionCandidate> candidates, IReadOnlyList<SagaDto> sagas, int count)
    {
        List<SuggestionDto> scored = [];
        foreach (SuggestionCandidate candidate in candidates)
        {
            SuggestionDto? suggestion = Score(candidate, sagas);
            if (suggestion is not null)
            {
                scored.Add(suggestion);
            }
        }

        return [.. scored
            .OrderByDescending(s => s.Score)
            .ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase)
            .DistinctBy(s => GameTitleKey.Create(s.Title))
            .Take(count)];
    }

    private static SuggestionDto? Score(SuggestionCandidate game, IReadOnlyList<SagaDto> sagas)
    {
        int score = 0;
        List<string> reasons = [];

        foreach (SagaDto saga in sagas)
        {
            SagaEntryDto? entry = saga.Entries.FirstOrDefault(e => e.GameIds.Contains(game.GameId));
            if (entry is null)
            {
                continue;
            }

            if (entry.Completed || entry.Playing)
            {
                return null;
            }

            List<SagaEntryDto> earlier = [.. saga.Entries.Where(e => e.Position < entry.Position)];
            if (entry.Dependency != SagaDependency.Independent && earlier.Any(e => !e.Completed))
            {
                return null;
            }

            SagaEntryDto? lastFinished = earlier.LastOrDefault(e => e.Completed);
            if (lastFinished is not null)
            {
                score += ContinuesSagaPoints;
                reasons.Add($"Continua a saga {saga.Name}: já terminaste {lastFinished.Title}");
            }
            else if (earlier.Count == 0 && saga.Entries.Count(e => e.GameIds.Count > 0) > 1)
            {
                score += StartsSagaPoints;
                reasons.Add($"É o primeiro da saga {saga.Name}, e tens mais jogos dela");
            }
        }

        if (game.PlaytimeMinutes > 0)
        {
            score += StartedOnSteamPoints;
            reasons.Add($"Já tens {Hours(game.PlaytimeMinutes)} na Steam e falta terminá-lo");
        }

        if (game.ReviewPercent is { } percent && game.ReviewCount >= MinReviews)
        {
            if (percent >= TopRatedPercent)
            {
                score += TopRatedPoints;
                reasons.Add($"Muito bem avaliado na Steam ({percent}%)");
            }
            else if (percent >= GoodRatedPercent)
            {
                score += GoodRatedPoints;
                reasons.Add($"Bem avaliado na Steam ({percent}%)");
            }
        }

        if (game.AverageMinutes is > 0 and <= ShortGameMinutes && game.PlaytimeMinutes == 0)
        {
            score += ShortGamePoints;
            reasons.Add($"Curto: cerca de {Hours(game.AverageMinutes.Value)} em média");
        }

        if (game.OnDeck)
        {
            score += OnDeckPoints;
            reasons.Add("Está marcado para o Deck");
        }

        return score > 0 ? new SuggestionDto(game.GameId, game.Title, game.PlatformName, score, reasons) : null;
    }

    private static string Hours(int minutes) =>
        minutes < 60 ? "menos de 1 h" : $"{(minutes / 60.0).ToString("0.#", Portuguese)} h";
}
