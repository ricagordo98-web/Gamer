using System.ComponentModel.DataAnnotations;

namespace Gamer.Api.Features.Auth;

public class AuthOptions
{
    public const string SectionName = "Auth";
    public const string DefaultPassword = "gamer";

    [Required]
    public string Username { get; init; } = string.Empty;

    [Required]
    public string Password { get; init; } = string.Empty;

    public string Issuer { get; init; } = "Gamer";

    public int ExpiryDays { get; init; } = 30;

    [Range(1, int.MaxValue)]
    public int MaxAttemptsPerMinute { get; init; } = 5;
}
