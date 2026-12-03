namespace Gamer.Contracts.Sagas;

public enum SagaDependency
{
    Required = 0,
    Recommended = 1,
    Independent = 2,
}

public record SagaEntryDto(
    int Position,
    string Title,
    SagaDependency Dependency,
    IReadOnlyList<int> GameIds,
    bool Completed,
    bool Playing);

public record SagaDto(string Slug, string Name, IReadOnlyList<SagaEntryDto> Entries);
