namespace Gamer.Contracts.Suggestions;

public record SuggestionDto(int GameId, string Title, string PlatformName, int Score, IReadOnlyList<string> Reasons);
