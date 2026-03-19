using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Guests.DTOs;

namespace SKCheckin.Application.Features.Guests;

public interface IGuestService
{
    Task<PagedResult<GuestDto>> GetByEventAsync(Guid eventId, int page = 1, int pageSize = 20, string? search = null, string? group = null, string? status = null);
    Task<Result<GuestDto>> GetByIdAsync(Guid id);
    Task<Result<GuestDto>> CreateAsync(CreateGuestRequest request);
    Task<Result<GuestDto>> UpdateAsync(Guid id, UpdateGuestRequest request);
    Task<Result> DeleteAsync(Guid id);
    Task<Result<GuestImportResult>> ImportFromFileAsync(Guid eventId, Stream fileStream, string fileName, Dictionary<string, string>? columnMappings = null);
    Task<Result<int>> GenerateQrCodesAsync(Guid eventId, List<Guid>? guestIds = null);
}
