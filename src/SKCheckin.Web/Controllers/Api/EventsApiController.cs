using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Features.Events;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Web.Controllers.Api;

[ApiController]
[Route("api/events")]
[Authorize]
public class EventsApiController : ControllerBase
{
    private readonly IEventService _eventService;

    public EventsApiController(IEventService eventService)
    {
        _eventService = eventService;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        [FromQuery] EventStatus? status = null)
    {
        var result = await _eventService.GetAllAsync(page, pageSize, search, status);
        return Ok(new
        {
            success = result.Success,
            data = result.Data,
            totalCount = result.TotalCount,
            page = result.Page,
            pageSize = result.PageSize,
            totalPages = result.TotalPages
        });
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id)
    {
        var result = await _eventService.GetByIdAsync(id);
        if (!result.Success)
            return NotFound(new { success = false, message = result.Message });

        return Ok(new { success = true, data = result.Data });
    }
}
