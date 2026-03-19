using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using SKCheckin.Application.Features.Checkins;
using SKCheckin.Application.Features.Checkins.DTOs;
using SKCheckin.Web.Hubs;

namespace SKCheckin.Web.Controllers.Api;

[ApiController]
[Route("api/checkin")]
[Authorize(AuthenticationSchemes = "Cookies,Bearer", Policy = "CheckinStaff")]
public class CheckinApiController : ControllerBase
{
    private readonly ICheckinService _checkinService;
    private readonly IHubContext<CheckinHub> _checkinHub;
    private readonly IHubContext<DashboardHub> _dashboardHub;
    private readonly ILogger<CheckinApiController> _logger;

    public CheckinApiController(
        ICheckinService checkinService,
        IHubContext<CheckinHub> checkinHub,
        IHubContext<DashboardHub> dashboardHub,
        ILogger<CheckinApiController> logger)
    {
        _checkinService = checkinService;
        _checkinHub = checkinHub;
        _dashboardHub = dashboardHub;
        _logger = logger;
    }

    [HttpPost("scan")]
    public async Task<IActionResult> Scan([FromBody] CheckinRequest request)
    {
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var result = await _checkinService.ProcessCheckinAsync(request, ipAddress);

        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message, errors = result.Errors });

        var response = result.Data!;

        // Broadcast async — SignalR errors must not break scan response
        try
        {
            var eventGroup = $"event-{request.EventId}";
            var dashboardGroup = $"dashboard-{request.EventId}";

            await _checkinHub.Clients.Group(eventGroup)
                .SendAsync("CheckinResult", response);

            await _dashboardHub.Clients.Group(dashboardGroup)
                .SendAsync("CheckinUpdate", response);

            var statsResult = await _checkinService.GetStatsAsync(request.EventId);
            if (statsResult.Success)
            {
                await _dashboardHub.Clients.Group(dashboardGroup)
                    .SendAsync("StatsUpdate", statsResult.Data);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SignalR broadcast failed for event {EventId}", request.EventId);
        }

        return Ok(new { success = true, data = response });
    }

    [HttpGet("recent")]
    public async Task<IActionResult> Recent([FromQuery] Guid eventId, [FromQuery] int count = 20)
    {
        var result = await _checkinService.GetRecentAsync(eventId, count);
        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message });

        return Ok(new { success = true, data = result.Data });
    }

    [HttpGet("stats")]
    public async Task<IActionResult> Stats([FromQuery] Guid eventId)
    {
        var result = await _checkinService.GetStatsAsync(eventId);
        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message });

        return Ok(new { success = true, data = result.Data });
    }
}
