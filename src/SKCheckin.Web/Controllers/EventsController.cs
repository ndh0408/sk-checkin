using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Features.Events;
using SKCheckin.Application.Features.Events.DTOs;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Web.Controllers;

[Authorize]
public class EventsController : Controller
{
    private readonly IEventService _eventService;

    public EventsController(IEventService eventService)
    {
        _eventService = eventService;
    }

    public async Task<IActionResult> Index(int page = 1, int pageSize = 20, string? search = null, EventStatus? status = null)
    {
        var result = await _eventService.GetAllAsync(page, pageSize, search, status);
        ViewBag.Search = search;
        ViewBag.Status = status;
        ViewBag.Page = page;
        ViewBag.PageSize = pageSize;
        ViewBag.TotalPages = result.TotalPages;
        return View(result.Data);
    }

    [Authorize(Policy = "EventAdmin")]
    public IActionResult Create()
    {
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = "EventAdmin")]
    public async Task<IActionResult> Create(CreateEventRequest request)
    {
        if (!ModelState.IsValid) return View(request);

        var result = await _eventService.CreateAsync(request);
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Message ?? "Failed to create event.");
            return View(request);
        }

        TempData["Success"] = "Event created successfully.";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Policy = "EventAdmin")]
    public async Task<IActionResult> Edit(Guid id)
    {
        var result = await _eventService.GetByIdAsync(id);
        if (!result.Success) return NotFound();
        return View(result.Data);
    }

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = "EventAdmin")]
    public async Task<IActionResult> Edit(Guid id, UpdateEventRequest request)
    {
        if (!ModelState.IsValid)
        {
            var current = await _eventService.GetByIdAsync(id);
            return View(current.Data);
        }

        var result = await _eventService.UpdateAsync(id, request);
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Message ?? "Failed to update event.");
            var current = await _eventService.GetByIdAsync(id);
            return View(current.Data);
        }

        TempData["Success"] = "Event updated successfully.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Details(Guid id)
    {
        var result = await _eventService.GetByIdAsync(id);
        if (!result.Success) return NotFound();
        return View(result.Data);
    }

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = "EventAdmin")]
    public async Task<IActionResult> Clone(Guid id)
    {
        var result = await _eventService.CloneAsync(id);
        if (!result.Success)
        {
            TempData["Error"] = result.Message ?? "Failed to clone event.";
            return RedirectToAction(nameof(Index));
        }

        TempData["Success"] = "Event cloned successfully.";
        return RedirectToAction(nameof(Edit), new { id = result.Data!.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = "EventAdmin")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var result = await _eventService.DeleteAsync(id);
        if (!result.Success)
        {
            TempData["Error"] = result.Message ?? "Failed to delete event.";
        }
        else
        {
            TempData["Success"] = "Event deleted successfully.";
        }

        return RedirectToAction(nameof(Index));
    }
}
