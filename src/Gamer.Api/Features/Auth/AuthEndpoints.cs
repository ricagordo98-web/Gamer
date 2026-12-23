using System.Net;
using Gamer.Api.Infrastructure;
using Gamer.Contracts.Auth;

namespace Gamer.Api.Features.Auth;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/auth").RequireRateLimiting(AuthRateLimit.Policy);

        group.MapPost("/login", (LoginRequest request, IAuthService auth, HttpContext context) =>
            ToResult(auth.Login(request, IsLocal(context.Connection)), StatusCodes.Status401Unauthorized, "Utilizador ou palavra-passe errados."))
            .AddEndpointFilter<ValidationFilter<LoginRequest>>();

        group.MapPut("/password", (ChangePasswordRequest request, IAuthService auth, HttpContext context) =>
            ToResult(auth.ChangePassword(request, IsLocal(context.Connection)), StatusCodes.Status400BadRequest, "A palavra-passe atual não está certa."))
            .AddEndpointFilter<ValidationFilter<ChangePasswordRequest>>();

        return app;
    }

    private static IResult ToResult(AuthResult result, int invalidStatus, string invalidDetail) => result.Outcome switch
    {
        AuthOutcome.Success => Results.Ok(result.Response),
        AuthOutcome.LocalOnly => Results.Problem(
            statusCode: StatusCodes.Status403Forbidden,
            title: "Initial password not changed.",
            detail: "Ainda não escolheste a tua palavra-passe. Faz a primeira entrada no PC onde corre o Gamer."),
        _ => Results.Problem(statusCode: invalidStatus, title: "Invalid credentials.", detail: invalidDetail),
    };

    private static bool IsLocal(ConnectionInfo connection) =>
        connection.RemoteIpAddress is { } remote
        && (IPAddress.IsLoopback(remote.IsIPv4MappedToIPv6 ? remote.MapToIPv4() : remote) || remote.Equals(connection.LocalIpAddress));
}
