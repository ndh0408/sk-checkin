namespace SKCheckin.Application.Contracts.Services;

public interface IQrCodeService
{
    string GenerateQrToken(Guid eventId, Guid guestId, string invitationCode, string qrSecret);
    bool VerifyQrToken(string qrData, string qrSecret, out Guid eventId, out Guid guestId, out string invitationCode);
    byte[] GenerateQrImage(string data, int size = 300);
}
