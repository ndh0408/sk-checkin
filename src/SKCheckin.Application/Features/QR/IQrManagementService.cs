using SKCheckin.Application.Common;

namespace SKCheckin.Application.Features.QR;

public interface IQrManagementService
{
    Task<Result<int>> GenerateBatchAsync(Guid eventId, List<Guid>? guestIds = null);
    Task<Result<byte[]>> GetQrImageAsync(Guid guestId, int size = 300);
}
