using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Gamer.Contracts.Auth;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Gamer.Api.Features.Auth;

public enum AuthOutcome
{
    Success,
    InvalidCredentials,
    LocalOnly,
}

public record AuthResult(AuthOutcome Outcome, LoginResponse? Response = null);

public interface IAuthService
{
    AuthResult Login(LoginRequest request, bool isLocal);
    AuthResult ChangePassword(ChangePasswordRequest request, bool isLocal);
}

public class AuthService(ICredentialStore credentials, IOptions<AuthOptions> options, TimeProvider clock) : IAuthService
{
    private readonly AuthOptions _options = options.Value;

    public AuthResult Login(LoginRequest request, bool isLocal)
    {
        bool valid = SecureCompare.AreEqual(request.Username, _options.Username) & credentials.VerifyPassword(request.Password);
        if (Reject(valid, isLocal) is { } rejection)
        {
            return rejection;
        }

        return new AuthResult(AuthOutcome.Success, credentials.UsesDefaultPassword
            ? new LoginResponse(string.Empty, clock.GetUtcNow(), true)
            : CreateToken());
    }

    public AuthResult ChangePassword(ChangePasswordRequest request, bool isLocal)
    {
        if (Reject(credentials.VerifyPassword(request.CurrentPassword), isLocal) is { } rejection)
        {
            return rejection;
        }

        credentials.ChangePassword(request.NewPassword);
        return new AuthResult(AuthOutcome.Success, CreateToken());
    }

    private AuthResult? Reject(bool valid, bool isLocal)
    {
        if (credentials.UsesDefaultPassword && !isLocal)
        {
            return new AuthResult(AuthOutcome.LocalOnly);
        }

        return valid ? null : new AuthResult(AuthOutcome.InvalidCredentials);
    }

    private LoginResponse CreateToken()
    {
        DateTimeOffset expiresAt = clock.GetUtcNow().AddDays(_options.ExpiryDays);
        JwtSecurityToken token = new(
            issuer: _options.Issuer,
            audience: _options.Issuer,
            claims: [new Claim(ClaimTypes.Name, _options.Username)],
            expires: expiresAt.UtcDateTime,
            signingCredentials: new SigningCredentials(credentials.SigningKey, SecurityAlgorithms.HmacSha256));

        return new LoginResponse(new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }
}
