using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Features.Events;
using SKCheckin.Application.Features.Guests;
using SKCheckin.Application.Features.Guests.DTOs;
using SKCheckin.Web.Filters;

namespace SKCheckin.Web.Controllers;

[Authorize]
[ServiceFilter(typeof(EventAccessFilter))]
[Route("Guests/{eventId:guid}")]
public class GuestsController : Controller
{
    private readonly IGuestService _guestService;
    private readonly IEventService _eventService;

    public GuestsController(IGuestService guestService, IEventService eventService)
    {
        _guestService = guestService;
        _eventService = eventService;
    }

    private async Task LoadEventToViewBag(Guid eventId)
    {
        var eventResult = await _eventService.GetByIdAsync(eventId);
        if (eventResult.Success) ViewBag.Event = eventResult.Data;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(Guid eventId, int page = 1, int pageSize = 20, string? search = null, string? group = null, string? status = null)
    {
        await LoadEventToViewBag(eventId);

        var result = await _guestService.GetByEventAsync(eventId, page, pageSize, search, group, status);
        ViewBag.EventId = eventId;
        ViewBag.Search = search;
        ViewBag.Group = group;
        ViewBag.Status = status;
        ViewBag.Page = page;
        ViewBag.PageSize = pageSize;
        ViewBag.TotalPages = result.TotalPages;
        ViewBag.TotalCount = result.TotalCount;
        return View(result.Data);
    }

    [HttpGet("Create")]
    public async Task<IActionResult> Create(Guid eventId)
    {
        await LoadEventToViewBag(eventId);
        ViewBag.EventId = eventId;
        return View();
    }

    [HttpPost("Create")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Guid eventId, CreateGuestRequest request)
    {
        if (!ModelState.IsValid)
        {
            await LoadEventToViewBag(eventId);
            ViewBag.EventId = eventId;
            return View(request);
        }

        var result = await _guestService.CreateAsync(request);
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Message ?? "Failed to create guest.");
            await LoadEventToViewBag(eventId);
            ViewBag.EventId = eventId;
            return View(request);
        }

        TempData["Success"] = "Guest created successfully.";
        return RedirectToAction(nameof(Index), new { eventId });
    }

    [HttpGet("Edit/{id:guid}")]
    public async Task<IActionResult> Edit(Guid eventId, Guid id)
    {
        await LoadEventToViewBag(eventId);
        ViewBag.EventId = eventId;

        var result = await _guestService.GetByIdAsync(id);
        if (!result.Success) return NotFound();
        return View(result.Data);
    }

    [HttpPost("Edit/{id:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid eventId, Guid id, UpdateGuestRequest request)
    {
        if (!ModelState.IsValid)
        {
            await LoadEventToViewBag(eventId);
            ViewBag.EventId = eventId;
            var current = await _guestService.GetByIdAsync(id);
            return View(current.Data);
        }

        var result = await _guestService.UpdateAsync(id, request);
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Message ?? "Failed to update guest.");
            await LoadEventToViewBag(eventId);
            ViewBag.EventId = eventId;
            var current = await _guestService.GetByIdAsync(id);
            return View(current.Data);
        }

        TempData["Success"] = "Guest updated successfully.";
        return RedirectToAction(nameof(Index), new { eventId });
    }

    [HttpPost("Delete/{id:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid eventId, Guid id)
    {
        var result = await _guestService.DeleteAsync(id);
        if (!result.Success)
            TempData["Error"] = result.Message ?? "Failed to delete guest.";
        else
            TempData["Success"] = "Guest deleted successfully.";

        return RedirectToAction(nameof(Index), new { eventId });
    }

    [HttpGet("Import")]
    public async Task<IActionResult> Import(Guid eventId)
    {
        await LoadEventToViewBag(eventId);
        ViewBag.EventId = eventId;
        return View();
    }

    [HttpPost("Import")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Import(Guid eventId, IFormFile file, Dictionary<string, string>? columnMappings = null)
    {
        if (file == null || file.Length == 0)
        {
            ModelState.AddModelError(string.Empty, "Please select a file to import.");
            await LoadEventToViewBag(eventId);
            ViewBag.EventId = eventId;
            return View();
        }

        if (file.Length > 10 * 1024 * 1024)
        {
            ModelState.AddModelError(string.Empty, "File too large. Maximum 10MB.");
            await LoadEventToViewBag(eventId);
            ViewBag.EventId = eventId;
            return View();
        }

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext is not ".xlsx" and not ".xls" and not ".csv")
        {
            ModelState.AddModelError(string.Empty, "Invalid file type. Use .xlsx, .xls, or .csv");
            await LoadEventToViewBag(eventId);
            ViewBag.EventId = eventId;
            return View();
        }

        using var stream = file.OpenReadStream();
        var result = await _guestService.ImportFromFileAsync(eventId, stream, file.FileName, columnMappings);

        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Message ?? "Import failed.");
            await LoadEventToViewBag(eventId);
            ViewBag.EventId = eventId;
            return View();
        }

        var importResult = result.Data!;
        TempData["Success"] = $"Import completed: {importResult.SuccessCount} succeeded, {importResult.ErrorCount} errors out of {importResult.TotalRows} rows.";

        if (importResult.Errors.Count > 0)
            TempData["ImportErrors"] = System.Text.Json.JsonSerializer.Serialize(importResult.Errors);

        return RedirectToAction(nameof(Index), new { eventId });
    }

    [HttpPost("GenerateQr")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateQr(Guid eventId, List<Guid>? guestIds = null)
    {
        var result = await _guestService.GenerateQrCodesAsync(eventId, guestIds);
        if (!result.Success)
            TempData["Error"] = result.Message ?? "Failed to generate QR codes.";
        else
            TempData["Success"] = $"Generated QR codes for {result.Data} guests.";

        return RedirectToAction(nameof(Index), new { eventId });
    }
}
