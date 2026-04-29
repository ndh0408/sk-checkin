using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Dashboard;
using SKCheckin.Application.Features.Events;
using SKCheckin.Web.Filters;

namespace SKCheckin.Web.Controllers;

[Authorize(Policy = PolicyNames.OrgMember)]
[ServiceFilter(typeof(EventAccessFilter))]
public class DashboardController : Controller
{
    private readonly IDashboardService _dashboardService;
    private readonly IEventService _eventService;

    public DashboardController(IDashboardService dashboardService, IEventService eventService)
    {
        _dashboardService = dashboardService;
        _eventService = eventService;
    }

    public async Task<IActionResult> Index(Guid? eventId)
    {
        var eventsResult = await _eventService.GetAllAsync(1, 20);
        ViewBag.Events = eventsResult.Data;

        if (eventId.HasValue)
        {
            var eventResult = await _eventService.GetByIdAsync(eventId.Value);
            if (eventResult.Success)
                ViewBag.BackgroundImageUrl = eventResult.Data?.BackgroundImageUrl;

            var result = await _dashboardService.GetDashboardAsync(eventId.Value);
            if (result.Success) return View(result.Data);
        }

        return View();
    }
}
