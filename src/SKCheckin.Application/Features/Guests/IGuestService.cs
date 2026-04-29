using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Guests.DTOs;

namespace SKCheckin.Application.Features.Guests;

public interface IGuestService
{
    Task<PagedResult<GuestDto>> GetByEventAsync(
        Guid eventId, int page = 1, int pageSize = 20,
        string? search = null, string? group = null, string? status = null,
        string? sortBy = null, bool sortDesc = false,
        DateTime? checkinFrom = null, DateTime? checkinTo = null);
    Task<Result<int>> BulkUpdateGroupAsync(Guid eventId, List<Guid> guestIds, string? newGroup);
    Task<Result<GuestDto>> GetByIdAsync(Guid id);
    Task<Result<GuestDto>> CreateAsync(CreateGuestRequest request);
    Task<Result<GuestDto>> UpdateAsync(Guid id, UpdateGuestRequest request);
    Task<Result> DeleteAsync(Guid id);
    Task<Result<int>> GenerateQrCodesAsync(Guid eventId, List<Guid>? guestIds = null);
    Task<Result> UpdateSeatAsync(Guid eventId, Guid guestId, string? seatNumber);
    Task<Result<byte[]>> GetQrImageAsync(Guid eventId, Guid guestId);
    Task<Result> CancelGuestAsync(Guid eventId, Guid guestId);
    Task<Result<GuestDto>> WalkInAsync(Guid eventId, string fullName, int slotCount = 1);
    Task<Result<List<GuestDto>>> GetNotCheckedInAsync(Guid eventId, string? search = null);
    Task<Result<int>> BulkDeleteAsync(Guid eventId, List<Guid> guestIds);
    Task<Result<int>> BulkCancelAsync(Guid eventId, List<Guid> guestIds);
}
