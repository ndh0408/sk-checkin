using System.Security.Cryptography;
using System.Text;
using QRCoder;
using SKCheckin.Application.Contracts.Services;

namespace SKCheckin.Infrastructure.Services;

public class QrCodeService : IQrCodeService
{
    /// <summary>
    /// Generate HMAC-signed QR token: eventId|guestId|invitationCode|signature
    /// No expiration - QR codes are permanent and tied to the guest forever.
    /// </summary>
    public string GenerateQrToken(Guid eventId, Guid guestId, string invitationCode, string qrSecret)
    {
        var payload = $"{eventId}|{guestId}|{invitationCode}";
        var signature = ComputeHmac(payload, qrSecret);
        return $"{payload}|{signature}";
    }

    /// <summary>
    /// Verify QR token signature and extract data. No expiration check.
    /// </summary>
    public bool VerifyQrToken(string qrData, string qrSecret, out Guid eventId, out Guid guestId, out string invitationCode)
    {
        eventId = Guid.Empty;
        guestId = Guid.Empty;
        invitationCode = string.Empty;

        if (string.IsNullOrWhiteSpace(qrData)) return false;

        var parts = qrData.Split('|');
        // Support both old format (5 parts with timestamp) and new format (4 parts without)
        if (parts.Length == 5)
        {
            // Old format: eventId|guestId|invitationCode|timestamp|signature
            if (!Guid.TryParse(parts[0], out eventId)) return false;
            if (!Guid.TryParse(parts[1], out guestId)) return false;
            invitationCode = parts[2];

            var payload = $"{parts[0]}|{parts[1]}|{parts[2]}|{parts[3]}";
            var expectedSignature = ComputeHmac(payload, qrSecret);
            return CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(parts[4]),
                Encoding.UTF8.GetBytes(expectedSignature)
            );
        }
        else if (parts.Length == 4)
        {
            // New format: eventId|guestId|invitationCode|signature
            if (!Guid.TryParse(parts[0], out eventId)) return false;
            if (!Guid.TryParse(parts[1], out guestId)) return false;
            invitationCode = parts[2];

            var payload = $"{parts[0]}|{parts[1]}|{parts[2]}";
            var expectedSignature = ComputeHmac(payload, qrSecret);
            return CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(parts[3]),
                Encoding.UTF8.GetBytes(expectedSignature)
            );
        }

        return false;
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
