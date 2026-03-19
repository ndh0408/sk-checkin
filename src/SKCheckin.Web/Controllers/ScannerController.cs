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
        var eventsResult = await _eventService.GetAllAsync(1, 100);
        ViewBag.Events = eventsResult.Data;
        ViewBag.SelectedEventId = eventId;
        return View();
    }
}
