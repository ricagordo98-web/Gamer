namespace Gamer.Api.Features.Suggestions;

public static class SuggestionEndpoints
{
    public static IEndpointRouteBuilder MapSuggestionEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/suggestions", async (SuggestionService suggestions, CancellationToken ct) =>
            Results.Ok(await suggestions.GetAsync(ct))).RequireAuthorization();

        return app;
    }
}
