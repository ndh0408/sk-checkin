using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Checkins;
using SKCheckin.Application.Features.Checkins.DTOs;
using SKCheckin.Web.Filters;

namespace SKCheckin.Web.Controllers.Api;

[ApiController]
[Route("api/checkin")]
[Authorize(AuthenticationSchemes = AuthSchemes.CookiesAndBearer, Policy = PolicyNames.Scanner)]
public class CheckinApiController : ControllerBase
{
    private readonly ICheckinService _checkinService;
    private readonly IRealtimeNotificationService _notifications;
    private readonly IEventAuthorizationService _eventAuth;
    private readonly ICurrentUserService _currentUser;

    public CheckinApiController(
        ICheckinService checkinService,
        IRealtimeNotificationService notifications,
        IEventAuthorizationService eventAuth,
        ICurrentUserService currentUser)
    {
        _checkinService = checkinService;
        _notifications = notifications;
        _eventAuth = eventAuth;
        _currentUser = currentUser;
    }

    [HttpPost("scan")]
    [ServiceFilter(typeof(IdempotencyFilter))]
    [EventScoped(minimumRole: SKCheckin.Domain.Enums.EventRole.Staff)]
    public async Task<IActionResult> Scan([FromBody] CheckinRequest request)
    {
        if (!_currentUser.IsAuthenticated)
            return Unauthorized(new { success = false, message = "Tai khoan da bi vo hieu hoa." });

        if (!await _eventAuth.CanAccessEventAsync(request.EventId))
            return Forbid();

        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var result = await _checkinService.ProcessCheckinAsync(request, ipAddress);
        return await BuildCheckinAttemptResponseAsync(request.EventId, result);
    }

    [HttpGet("recent")]
    [EventScoped]
    public async Task<IActionResult> Recent([FromQuery] Guid eventId, [FromQuery] int count = 20)
    {
        if (!await _eventAuth.CanAccessEventAsync(eventId))
            return Forbid();

        var result = await _checkinService.GetRecentAsync(eventId, count);
        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message });

        return Ok(new { success = true, data = result.Data });
    }

    [HttpGet("stats")]
    [EventScoped]
    public async Task<IActionResult> Stats([FromQuery] Guid eventId)
    {
        if (!await _eventAuth.CanAccessEventAsync(eventId))
            return Forbid();

        var result = await _checkinService.GetStatsAsync(eventId);
        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message });

        return Ok(new { success = true, data = result.Data });
    }

    [HttpPost("manual")]
    [ServiceFilter(typeof(IdempotencyFilter))]
    [EventScoped(minimumRole: SKCheckin.Domain.Enums.EventRole.Staff)]
    public async Task<IActionResult> ManualCheckin([FromBody] ManualCheckinRequest request)
    {
        if (!await _eventAuth.CanAccessEventAsync(request.EventId))
            return Forbid();

        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var result = await _checkinService.ManualCheckinAsync(request.EventId, request.GuestId, request.GateId, ipAddress);
        return await BuildCheckinAttemptResponseAsync(request.EventId, result);
    }

    [HttpPost("undo")]
    [Authorize(AuthenticationSchemes = AuthSchemes.CookiesAndBearer, Policy = PolicyNames.OrgMember)]
    [ServiceFilter(typeof(IdempotencyFilter))]
    [EventScoped(minimumRole: SKCheckin.Domain.Enums.EventRole.Operator)]
    public async Task<IActionResult> UndoCheckin([FromBody] UndoCheckinRequest request)
    {
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var result = await _checkinService.UndoCheckinAsync(request.EventId, request.GuestId, ipAddress);
        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message });

        return Ok(new { success = true, message = result.Message });
    }

    private async Task<IActionResult> BuildCheckinAttemptResponseAsync(Guid eventId, Result<CheckinResponse> result)
    {
        if (result.Data == null)
            return BadRequest(new { success = false, message = result.Message, errors = result.Errors });

        if (result.Data.Success)
        {
            await _notifications.BroadcastCheckinAsync(eventId, result.Data);

            var statsResult = await _checkinService.GetStatsAsync(eventId);
            if (statsResult.Success)
                await _notifications.BroadcastStatsUpdateAsync(eventId, statsResult.Data!);
        }

        return Ok(new
        {
            success = result.Data.Success,
            message = result.Data.Message,
            data = result.Data
        });
    }
}

public record ManualCheckinRequest(Guid EventId, Guid GuestId, Guid? GateId = null);
public record UndoCheckinRequest(Guid EventId, Guid GuestId);
