using Gamer.Contracts.Sagas;

namespace Gamer.Api.Domain;

public class Saga
{
    public int Id { get; set; }
    public required string Slug { get; set; }
    public required string Name { get; set; }
    public List<SagaEntry> Entries { get; set; } = [];
}

public class SagaEntry
{
    public int Id { get; set; }
    public int SagaId { get; set; }
    public int Position { get; set; }
    public required string Title { get; set; }
    public string Aliases { get; set; } = string.Empty;
    public SagaDependency Dependency { get; set; }
}
