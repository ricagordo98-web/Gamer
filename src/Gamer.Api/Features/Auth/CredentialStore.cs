using System.Security.Cryptography;
using System.Text.Json;
using Gamer.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Gamer.Api.Features.Auth;

public interface ICredentialStore
{
    SymmetricSecurityKey SigningKey { get; }
    bool UsesDefaultPassword { get; }
    bool VerifyPassword(string password);
    void ChangePassword(string newPassword);
}

public sealed class CredentialStore : ICredentialStore
{
    public const string FileName = "auth.json";

    private const int KeyBytes = 64;

    private readonly PasswordHasher<string> _hasher = new();
    private readonly AuthOptions _options;
    private readonly string _path;
    private volatile State _state;

    public CredentialStore(IOptions<AuthOptions> options, DatabaseFile database)
    {
        _options = options.Value;
        _path = Path.Combine(database.Folder, FileName);
        _state = File.Exists(_path) ? Load() : Save(new StoredCredentials(NewKey(), null));
    }

    public SymmetricSecurityKey SigningKey => _state.SigningKey;

    public bool UsesDefaultPassword => _state.Stored.PasswordHash is null && _options.Password == AuthOptions.DefaultPassword;

    public bool VerifyPassword(string password) =>
        _state.Stored.PasswordHash is { } hash
            ? _hasher.VerifyHashedPassword(_options.Username, hash, password) != PasswordVerificationResult.Failed
            : SecureCompare.AreEqual(password, _options.Password);

    public void ChangePassword(string newPassword) =>
        _state = Save(new StoredCredentials(NewKey(), _hasher.HashPassword(_options.Username, newPassword)));

    private State Load()
    {
        try
        {
            StoredCredentials? stored = JsonSerializer.Deserialize<StoredCredentials>(File.ReadAllText(_path));
            if (stored?.JwtKey is { Length: > 0 })
            {
                return new State(stored);
            }
        }
        catch (Exception exception) when (exception is JsonException or FormatException)
        {
            throw new InvalidOperationException($"The credentials file \"{_path}\" is damaged. Delete it to go back to the initial password.", exception);
        }

        throw new InvalidOperationException($"The credentials file \"{_path}\" is damaged. Delete it to go back to the initial password.");
    }

    private State Save(StoredCredentials stored)
    {
        string temporary = $"{_path}.tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(stored));
        File.Move(temporary, _path, true);
        return new State(stored);
    }

    private static string NewKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(KeyBytes));

    private sealed record StoredCredentials(string JwtKey, string? PasswordHash);

    private sealed class State(StoredCredentials stored)
    {
        public StoredCredentials Stored { get; } = stored;
        public SymmetricSecurityKey SigningKey { get; } = new(Convert.FromBase64String(stored.JwtKey));
    }
}
