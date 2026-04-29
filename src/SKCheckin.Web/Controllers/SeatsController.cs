using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Events;
using SKCheckin.Application.Features.Guests;

namespace SKCheckin.Web.Controllers;

[Authorize(Policy = PolicyNames.Scanner)]
public class SeatsController : Controller
{
    private readonly IEventService _eventService;
    private readonly IGuestService _guestService;

    public SeatsController(IEventService eventService, IGuestService guestService)
    {
        _eventService = eventService;
        _guestService = guestService;
    }

    public async Task<IActionResult> Index(Guid? eventId = null)
    {
        var eventsResult = await _eventService.GetCheckinOpenEventsAsync();
        ViewBag.Events = eventsResult.Data;
        ViewBag.SelectedEventId = eventId;

        if (eventId.HasValue)
        {
            // Check if event is still open for checkin
            if (eventsResult.Data == null || !eventsResult.Data.Any(e => e.Id == eventId.Value))
            {
                ViewBag.SelectedEventId = null;
                ViewBag.EventClosed = true;
                return View();
            }

            var eventResult = await _eventService.GetByIdAsync(eventId.Value);
            if (eventResult.Success) ViewBag.Event = eventResult.Data;

            var result = await _guestService.GetByEventAsync(eventId.Value, 1, 50000, status: "CheckedIn");
            ViewBag.Guests = result.Data;
        }

        return View();
    }

    /// <summary>
    /// Visual seat map — renders an auditorium-style grid of rows × seatsPerRow so staff
    /// can see at a glance who is sitting where. Click empty seat to assign a guest from the
    /// "not yet seated" list on the side. Default 10 seats per row, override via ?rowSize=.
    /// </summary>
    public async Task<IActionResult> Map(Guid eventId, int rowSize = 10)
    {
        var eventResult = await _eventService.GetByIdAsync(eventId);
        if (!eventResult.Success) return NotFound();

        var guestsResult = await _guestService.GetByEventAsync(eventId, 1, 50000, status: "CheckedIn");

        ViewBag.Event = eventResult.Data;
        ViewBag.EventId = eventId;
        ViewBag.RowSize = rowSize < 2 ? 10 : Math.Min(rowSize, 30);
        ViewBag.Guests = guestsResult.Data;
        return View();
    }
}
