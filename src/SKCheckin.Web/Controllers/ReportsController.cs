using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Checkins;
using SKCheckin.Application.Features.Events;
using SKCheckin.Web.Filters;

namespace SKCheckin.Web.Controllers;

[Authorize(Policy = PolicyNames.OrgMember)]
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

    public async Task<IActionResult> Index(Guid? eventId)
    {
        var eventsResult = await _eventService.GetAllAsync(1, 100);
        ViewBag.Events = eventsResult.Data;
        ViewBag.SelectedEventId = eventId;

        if (eventId.HasValue)
        {
            var statsResult = await _checkinService.GetStatsAsync(eventId.Value);
            ViewBag.Stats = statsResult.Success ? statsResult.Data : null;

            var recentResult = await _checkinService.GetRecentAsync(eventId.Value, 50);
            ViewBag.Checkins = recentResult.Success ? recentResult.Data : null;
        }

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

    /// <summary>
    /// Side-by-side comparison of up to 5 events. Shows total guests, checked-in count,
    /// attendance %, and a small timeline for each event so the admin can see which
    /// events performed best.
    /// </summary>
    public async Task<IActionResult> Compare(Guid[]? ids)
    {
        // Event picker — show all events the user can see (up to 100 recent).
        var eventsResult = await _eventService.GetAllAsync(1, 100);
        ViewBag.AllEvents = eventsResult.Data;

        var selected = new List<(Application.Features.Events.DTOs.EventDto Event, Application.Features.Checkins.DTOs.CheckinStatsDto? Stats)>();
        if (ids != null && ids.Length > 0)
        {
            foreach (var id in ids.Take(5)) // cap at 5 to keep the view readable
            {
                var ev = await _eventService.GetByIdAsync(id);
                if (!ev.Success) continue;
                var stats = await _checkinService.GetStatsAsync(id);
                selected.Add((ev.Data!, stats.Success ? stats.Data : null));
            }
        }

        ViewBag.Selected = selected;
        ViewBag.SelectedIds = ids ?? Array.Empty<Guid>();
        return View();
    }
}
