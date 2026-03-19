using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Features.Checkins;
using SKCheckin.Application.Features.Events;
using SKCheckin.Web.Filters;

namespace SKCheckin.Web.Controllers;

[Authorize]
[ServiceFilter(typeof(EventAccessFilter))]
public class ReportsController : Controller
{
    private readonly ICheckinService _checkinService;
    private readonly IEventService _eventService;

    public ReportsController(ICheckinService checkinService, IEventService eventService)
    {
        _checkinService = checkinService;
        _eventService = eventService;
    }

    public async Task<IActionResult> Index()
    {
        var eventsResult = await _eventService.GetAllAsync(1, 100);
        ViewBag.Events = eventsResult.Data;
        return View();
    }

    public async Task<IActionResult> EventReport(Guid eventId)
    {
        var eventResult = await _eventService.GetByIdAsync(eventId);
        if (!eventResult.Success) return NotFound();

        var statsResult = await _checkinService.GetStatsAsync(eventId);
        var summaryResult = await _eventService.GetSummaryAsync(eventId);

        ViewBag.Event = eventResult.Data;
        ViewBag.Summary = summaryResult.Success ? summaryResult.Data : null;
        ViewBag.Stats = statsResult.Success ? statsResult.Data : null;

        return View();
    }

    public async Task<IActionResult> CheckinHistory(Guid eventId, int count = 100)
    {
        var eventResult = await _eventService.GetByIdAsync(eventId);
        if (!eventResult.Success) return NotFound();

        var recentResult = await _checkinService.GetRecentAsync(eventId, count);

        ViewBag.Event = eventResult.Data;
        ViewBag.Checkins = recentResult.Success ? recentResult.Data : new List<Application.Features.Checkins.DTOs.RecentCheckinDto>();

        return View();
    }
}
