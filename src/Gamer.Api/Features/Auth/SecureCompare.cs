using System.Security.Cryptography;
using System.Text;

namespace Gamer.Api.Features.Auth;

public static class SecureCompare
{
    public static bool AreEqual(string left, string right) =>
        CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(left)),
            SHA256.HashData(Encoding.UTF8.GetBytes(right)));
}
