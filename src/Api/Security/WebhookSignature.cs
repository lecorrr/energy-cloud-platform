using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace EnergyCloud.Api.Security;

/// <summary>
/// Checks who sent a message, as Standard Webhooks describes it: https://www.standardwebhooks.com. The sender signs the
/// id, the time and the body together, so none of the three can be changed or taken from another message.
/// </summary>
internal sealed class WebhookSignature(byte[] secret, TimeProvider time)
{
    private const string SecretPrefix = "whsec_";
    private const string Version = "v1,";
    private static readonly TimeSpan _maxAge = TimeSpan.FromMinutes(5);

    public static byte[] ReadSecret(string text) => text.StartsWith(SecretPrefix, StringComparison.Ordinal)
        ? Convert.FromBase64String(text[SecretPrefix.Length..])
        : throw new FormatException($"A webhook secret starts with {SecretPrefix}");

    public bool IsValid(IHeaderDictionary headers, ReadOnlySpan<byte> body)
    {
        var (id, sentAt, signatures) = (headers["webhook-id"], headers["webhook-timestamp"], headers["webhook-signature"]);
        if (id is not [{ Length: > 0 }] || signatures is not [{ } listed] || sentAt is not [{ } seconds]
            || !long.TryParse(seconds, NumberStyles.None, CultureInfo.InvariantCulture, out var unix)
            || Math.Abs(time.GetUtcNow().ToUnixTimeSeconds() - unix) > _maxAge.TotalSeconds)
        {
            return false;
        }
        var expected = Version + Convert.ToBase64String(Sign($"{id}.{seconds}.", body));
        // While the sender changes its secret, there is one signature with the old and one with the new.
        return listed.Split(' ').Any(signature => CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(signature), Encoding.UTF8.GetBytes(expected)));
    }

    private byte[] Sign(string start, ReadOnlySpan<byte> body)
    {
        using var hmac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, secret);
        hmac.AppendData(Encoding.UTF8.GetBytes(start));
        hmac.AppendData(body);
        return hmac.GetHashAndReset();
    }
}
