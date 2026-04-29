using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Common;
using SKCheckin.Application.Features.EventUsers;
using SKCheckin.Application.Features.EventUsers.DTOs;
using SKCheckin.Web.Filters;

namespace SKCheckin.Web.Controllers.Api;

[ApiController]
[Route("api/events/{eventId:guid}/users")]
[Authorize(Policy = PolicyNames.OrgOwner)]
public class EventUsersApiController : ControllerBase
{
    private readonly IEventUserService _eventUserService;

    public EventUsersApiController(IEventUserService eventUserService)
    {
        _eventUserService = eventUserService;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll(Guid eventId)
    {
        var result = await _eventUserService.GetByEventAsync(eventId);
        if (!result.Success)
            return MapFailure(result.Message);

        return Ok(result.Data);
    }

    [HttpGet("available")]
    public async Task<IActionResult> GetAvailableUsers(Guid eventId)
    {
        var result = await _eventUserService.GetAvailableUsersAsync(eventId);
        if (!result.Success)
            return MapFailure(result.Message);

        return Ok(result.Data);
    }

    [HttpPost]
    [ServiceFilter(typeof(IdempotencyFilter))]
    public async Task<IActionResult> Assign(Guid eventId, [FromBody] AssignEventUserRequest request)
    {
        var result = await _eventUserService.AssignAsync(eventId, request);
        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message });

        return Ok(new { success = true, message = result.Message });
    }

    [HttpDelete("{userId:guid}")]
    public async Task<IActionResult> Remove(Guid eventId, Guid userId)
    {
        var result = await _eventUserService.RemoveAsync(eventId, userId);
        if (!result.Success)
            return MapFailure(result.Message);

        return Ok(new { success = true, message = result.Message });
    }

    private IActionResult MapFailure(string? message)
    {
        if (message == Msg.NoPermission || message == Msg.NoManagePermission)
            return Forbid();

        if (message == Msg.EventNotFound || message == Msg.UserNotFound)
            return NotFound(new { success = false, message });

        return BadRequest(new { success = false, message });
    }
}
