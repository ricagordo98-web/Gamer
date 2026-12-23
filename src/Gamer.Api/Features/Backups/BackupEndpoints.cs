using Gamer.Contracts.Backups;
using Microsoft.Data.Sqlite;

namespace Gamer.Api.Features.Backups;

public static class BackupEndpoints
{
    public static IEndpointRouteBuilder MapBackupEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/backups").RequireAuthorization();

        group.MapGet("/", async (IBackupService backups, CancellationToken ct) => Results.Ok(await backups.ListAsync(ct)));

        group.MapPost("/", async (IBackupService backups, CancellationToken ct) =>
        {
            try
            {
                await backups.CreateAsync(BackupKind.Manual, ct);
                return Results.Ok(await backups.ListAsync(ct));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SqliteException)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status500InternalServerError,
                    title: "Backup failed.",
                    detail: $"Não foi possível criar a cópia: {exception.Message}");
            }
        });

        group.MapGet("/{id}/file", (string id, IBackupService backups) =>
            backups.Find(id) is { } file ? Results.File(file.FullPath, "application/octet-stream", file.Id) : Results.NotFound());

        group.MapPost("/{id}/restore", async (string id, IBackupService backups, CancellationToken ct) =>
        {
            try
            {
                return await backups.RestoreAsync(id, ct)
                    ? Results.NoContent()
                    : Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Backup not found.", detail: "Esta cópia já não existe.");
            }
            catch (BackupException exception)
            {
                return Results.Problem(
                    statusCode: exception.IsBusy ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest,
                    title: "Restore failed.",
                    detail: exception.Message);
            }
        });

        return app;
    }
}
