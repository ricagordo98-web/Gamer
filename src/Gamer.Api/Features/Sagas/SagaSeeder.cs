using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Gamer.Api.Data;
using Gamer.Api.Domain;
using Gamer.Contracts.Sagas;
using Microsoft.EntityFrameworkCore;

namespace Gamer.Api.Features.Sagas;

public static class SagaSeeder
{
    private const string ResourceName = "sagas.json";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static async Task SeedAsync(GamerDbContext db, CancellationToken cancellationToken)
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("The saga catalog is missing from the assembly.");
        List<SeedSaga> catalog = await JsonSerializer.DeserializeAsync<List<SeedSaga>>(stream, Options, cancellationToken) ?? [];

        HashSet<string> existing = (await db.Sagas.Select(s => s.Slug).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        foreach (SeedSaga seed in catalog.Where(s => !existing.Contains(s.Slug)))
        {
            db.Sagas.Add(new Saga
            {
                Slug = seed.Slug,
                Name = seed.Name,
                Entries = [.. seed.Entries.Select((entry, index) => new SagaEntry
                {
                    Position = index + 1,
                    Title = entry.Title,
                    Aliases = string.Join('|', entry.Aliases),
                    Dependency = entry.Dependency,
                })],
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private sealed record SeedSaga(string Slug, string Name, List<SeedEntry> Entries);

    private sealed record SeedEntry(string Title, List<string> Aliases, SagaDependency Dependency);
}
