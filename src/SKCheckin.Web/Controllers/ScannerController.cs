using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Features.Events;

namespace SKCheckin.Web.Controllers;

[Authorize]
public class ScannerController : Controller
{
    private readonly IEventService _eventService;

    public ScannerController(IEventService eventService)
    {
        _eventService = eventService;
    }

    public async Task<IActionResult> Index(Guid? eventId = null)
    {
        var eventsResult = await _eventService.GetCheckinOpenEventsAsync();
        ViewBag.Events = eventsResult.Data;
        ViewBag.SelectedEventId = eventId;

        // If selected event is not in the open list, clear selection
        if (eventId.HasValue && eventsResult.Data != null && !eventsResult.Data.Any(e => e.Id == eventId.Value))
        {
            ViewBag.SelectedEventId = null;
            ViewBag.EventClosed = true;
        }

        return View();
    }
}
