namespace Gamer.Api.Features.Sagas;

public static class SagaEndpoints
{
    public static IEndpointRouteBuilder MapSagaEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/sagas", async (SagaService sagas, CancellationToken ct) =>
            Results.Ok(await sagas.GetAsync(ct))).RequireAuthorization();

        return app;
    }
}
