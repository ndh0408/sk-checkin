using System.Security.Cryptography;
using System.Text;
using QRCoder;
using SKCheckin.Application.Contracts.Services;

namespace SKCheckin.Infrastructure.Services;

public class QrCodeService : IQrCodeService
{
    // QR tokens valid for 30 days by default
    private const int DefaultTokenMaxAgeSeconds = 30 * 24 * 3600;

    /// <summary>
    /// Generate HMAC-signed QR token: eventId|guestId|invitationCode|timestamp|signature
    /// </summary>
    public string GenerateQrToken(Guid eventId, Guid guestId, string invitationCode, string qrSecret)
    {
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var payload = $"{eventId}|{guestId}|{invitationCode}|{timestamp}";
        var signature = ComputeHmac(payload, qrSecret);
        return $"{payload}|{signature}";
    }

    /// <summary>
    /// Verify QR token signature, extract data, and check token age
    /// </summary>
    public bool VerifyQrToken(string qrData, string qrSecret, out Guid eventId, out Guid guestId, out string invitationCode)
    {
        eventId = Guid.Empty;
        guestId = Guid.Empty;
        invitationCode = string.Empty;

        if (string.IsNullOrWhiteSpace(qrData)) return false;

        var parts = qrData.Split('|');
        if (parts.Length != 5) return false;

        if (!Guid.TryParse(parts[0], out eventId)) return false;
        if (!Guid.TryParse(parts[1], out guestId)) return false;
        invitationCode = parts[2];

        // Validate timestamp / token age
        if (!long.TryParse(parts[3], out var timestamp)) return false;
        var tokenAge = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - timestamp;
        if (tokenAge < 0 || tokenAge > DefaultTokenMaxAgeSeconds) return false;

        var payload = $"{parts[0]}|{parts[1]}|{parts[2]}|{parts[3]}";
        var expectedSignature = ComputeHmac(payload, qrSecret);

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(parts[4]),
            Encoding.UTF8.GetBytes(expectedSignature)
        );
    }

    /// <summary>
    /// Generate QR code image as PNG bytes
    /// </summary>
    public byte[] GenerateQrImage(string data, int size = 300)
    {
        using var qrGenerator = new QRCodeGenerator();
        var qrCodeData = qrGenerator.CreateQrCode(data, QRCodeGenerator.ECCLevel.M);
        using var qrCode = new PngByteQRCode(qrCodeData);
        return qrCode.GetGraphic(size / 33);
    }

    private static string ComputeHmac(string data, string key)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
        return Convert.ToBase64String(hash);
    }
}
