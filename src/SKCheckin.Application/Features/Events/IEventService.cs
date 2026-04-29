using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Events.DTOs;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Application.Features.Events;

public interface IEventService
{
    Task<PagedResult<EventSummaryDto>> GetAllAsync(
        int page = 1, int pageSize = 20,
        string? search = null, EventStatus? status = null,
        DateTime? fromDate = null, DateTime? toDate = null,
        string? sortBy = null, bool sortDesc = true);
    Task<Result<EventDto>> GetByIdAsync(Guid id);
    Task<Result<EventDto>> GetByCodeAsync(string code);
    Task<Result<EventDto>> CreateAsync(CreateEventRequest request);
    Task<Result<EventDto>> UpdateAsync(Guid id, UpdateEventRequest request);
    Task<Result<EventSummaryDto>> GetSummaryAsync(Guid id);
    Task<Result> DeleteAsync(Guid id);
    Task<Result<List<EventSummaryDto>>> GetCheckinOpenEventsAsync();
    Task<Result<EventDto>> CreateWithImageAsync(CreateEventRequest request, Stream? imageStream, string? imageFileName);
    Task<Result<EventDto>> UpdateWithImageAsync(Guid id, UpdateEventRequest request, Stream? imageStream, string? imageFileName);
}
