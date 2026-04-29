using System.Security.Cryptography;
using System.Text;
using QRCoder;
using SKCheckin.Application.Contracts.Services;

namespace SKCheckin.Infrastructure.Services;

/// <summary>
/// QR token format (v2):
///   eventId|guestId|invitationCode|issuedUnix|expiresUnix|signature
///
/// HMAC-SHA256 over the first 5 fields with the per-event QrSecret. Verification
/// re-derives the signature and compares constant-time. The token also enforces an
/// expiry — after expiresUnix the token is rejected even with a valid signature.
/// Legacy 4-part / 5-part tokens (no exp) are still accepted to keep
/// already-printed QR codes valid until the next regenerate; new tokens always use v2.
/// </summary>
public class QrCodeService : IQrCodeService
{
    public string GenerateQrToken(Guid eventId, Guid guestId, string invitationCode, string qrSecret)
    {
        var issued = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        // Default lifetime: 1 year. Long-lived enough for printed invitations to next
        // year's screening but bounded so a leaked guest export does not stay valid
        // forever. Per-event override can be added later via Event.QrTokenLifetimeDays.
        var expires = issued + 365L * 24 * 3600;
        var payload = $"{eventId}|{guestId}|{invitationCode}|{issued}|{expires}";
        var signature = ComputeHmac(payload, qrSecret);
        return $"{payload}|{signature}";
    }

    /// <summary>
    /// Verify QR token signature and extract data.
    ///
    /// Accepted formats:
    ///   v2 (6 parts): eventId|guestId|invitationCode|issued|expires|signature  — exp enforced.
    ///   v1-legacy (5 parts): eventId|guestId|invitationCode|timestamp|signature — exp NOT enforced.
    ///   v0-legacy (4 parts): eventId|guestId|invitationCode|signature           — exp NOT enforced.
    ///
    /// Length-mismatch or trailing-junk inputs are rejected before any cryptographic
    /// work to keep this method side-effect-free against malformed inputs and
    /// resistant to FixedTimeEquals length-mismatch exceptions.
    /// </summary>
    public bool VerifyQrToken(string qrData, string qrSecret, out Guid eventId, out Guid guestId, out string invitationCode)
    {
        eventId = Guid.Empty;
        guestId = Guid.Empty;
        invitationCode = string.Empty;

        if (string.IsNullOrWhiteSpace(qrData)) return false;
        // Hard cap: a real QR token is ~140 bytes; anything larger is malformed.
        if (qrData.Length > 1024) return false;

        var parts = qrData.Split('|');
        try
        {
            switch (parts.Length)
            {
                case 6:
                {
                    if (!Guid.TryParse(parts[0], out eventId)) return false;
                    if (!Guid.TryParse(parts[1], out guestId)) return false;
                    invitationCode = parts[2];
                    if (!long.TryParse(parts[4], out var exp)) return false;
                    if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > exp) return false;

                    var payload = $"{parts[0]}|{parts[1]}|{parts[2]}|{parts[3]}|{parts[4]}";
                    return SafeEquals(parts[5], ComputeHmac(payload, qrSecret));
                }
                case 5:
                {
                    if (!Guid.TryParse(parts[0], out eventId)) return false;
                    if (!Guid.TryParse(parts[1], out guestId)) return false;
                    invitationCode = parts[2];

                    var payload = $"{parts[0]}|{parts[1]}|{parts[2]}|{parts[3]}";
                    return SafeEquals(parts[4], ComputeHmac(payload, qrSecret));
                }
                case 4:
                {
                    if (!Guid.TryParse(parts[0], out eventId)) return false;
                    if (!Guid.TryParse(parts[1], out guestId)) return false;
                    invitationCode = parts[2];

                    var payload = $"{parts[0]}|{parts[1]}|{parts[2]}";
                    return SafeEquals(parts[3], ComputeHmac(payload, qrSecret));
                }
                default:
                    return false;
            }
        }
        catch
        {
            // Defensive: malformed inputs (e.g. mismatched-length signature for
            // FixedTimeEquals) should return false, not surface as 500.
            return false;
        }
    }

    public byte[] GenerateQrImage(string data, int size = 300)
    {
        using var qrGenerator = new QRCodeGenerator();
        // ECCLevel.Q tolerates ~25% data loss (vs M's 15%) — better for outdoor /
        // bright-projector events where the camera struggles to read the print.
        var qrCodeData = qrGenerator.CreateQrCode(data, QRCodeGenerator.ECCLevel.Q);
        using var qrCode = new PngByteQRCode(qrCodeData);
        return qrCode.GetGraphic(size / 33);
    }

    private static bool SafeEquals(string actual, string expected)
    {
        var a = Encoding.UTF8.GetBytes(actual);
        var b = Encoding.UTF8.GetBytes(expected);
        if (a.Length != b.Length) return false;
        return CryptographicOperations.FixedTimeEquals(a, b);
    }

    private static string ComputeHmac(string data, string key)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
        return Convert.ToBase64String(hash);
    }

    /// <summary>
    /// Generate a 128-bit random per-event signing secret. Replaces the prior
    /// <see cref="Guid.NewGuid"/> default, which was undocumented-CSPRNG-on-modern-.NET.
    /// </summary>
    public static string NewEventSecret()
        => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    /// <summary>
    /// Generate a 128-bit random invitation code in URL-safe form.
    /// Replaces the prior <c>Guid.NewGuid()[..8]</c> 32-bit code that was both
    /// collision-prone at 10k guests and exposed to every partner via DTOs.
    /// </summary>
    public static string NewInvitationCode(string? prefix = null)
    {
        var bytes = RandomNumberGenerator.GetBytes(16);
        // Base64 + URL-safe + strip padding. 22 chars, 128-bit entropy.
        var s = Convert.ToBase64String(bytes)
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');
        return string.IsNullOrEmpty(prefix) ? s : $"{prefix}-{s}";
    }
}
