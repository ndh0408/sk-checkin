using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Events;
using SKCheckin.Application.Features.Events.DTOs;
using static SKCheckin.Application.Common.FileValidation;

namespace SKCheckin.Web.Controllers;

[Authorize]
public class EventsController : Controller
{
    private readonly IEventService _eventService;
    private readonly IEventAuthorizationService _eventAuth;

    public EventsController(IEventService eventService, IEventAuthorizationService eventAuth)
    {
        _eventService = eventService;
        _eventAuth = eventAuth;
    }

    public IActionResult Index() => View();

    [Authorize(Policy = PolicyNames.OrgOwner)]
    public IActionResult Create() => View();

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = PolicyNames.OrgOwner)]
    public async Task<IActionResult> Create(CreateEventRequest request, IFormFile? backgroundImage)
    {
        if (!ModelState.IsValid) return View(request);

        if (!ValidateImage(backgroundImage, out var imageError))
        {
            ModelState.AddModelError("", imageError!);
            return View(request);
        }

        Stream? imageStream = backgroundImage is { Length: > 0 } ? backgroundImage.OpenReadStream() : null;
        try
        {
            var result = await _eventService.CreateWithImageAsync(request, imageStream, backgroundImage?.FileName);
            if (!result.Success)
            {
                ModelState.AddModelError(string.Empty, result.Message ?? "Failed to create event.");
                return View(request);
            }

            TempData["Success"] = "Event created successfully.";
            return RedirectToAction(nameof(Index));
        }
        finally { imageStream?.Dispose(); }
    }

    [Authorize(Policy = PolicyNames.OrgOwner)]
    public async Task<IActionResult> Edit(Guid id)
    {
        if (!await _eventAuth.CanManageEventAsync(id))
            return Forbid();

        var result = await _eventService.GetByIdAsync(id);
        if (!result.Success) return NotFound();
        return View(result.Data);
    }

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = PolicyNames.OrgOwner)]
    public async Task<IActionResult> Edit(Guid id, UpdateEventRequest request, IFormFile? backgroundImage)
    {
        if (!await _eventAuth.CanManageEventAsync(id))
            return Forbid();

        if (!ModelState.IsValid)
        {
            var current = await _eventService.GetByIdAsync(id);
            return View(current.Data);
        }

        if (!ValidateImage(backgroundImage, out var imageError))
        {
            ModelState.AddModelError("", imageError!);
            var current = await _eventService.GetByIdAsync(id);
            return View(current.Data);
        }

        Stream? imageStream = backgroundImage is { Length: > 0 } ? backgroundImage.OpenReadStream() : null;
        try
        {
            var result = await _eventService.UpdateWithImageAsync(id, request, imageStream, backgroundImage?.FileName);
            if (!result.Success)
            {
                ModelState.AddModelError(string.Empty, result.Message ?? "Failed to update event.");
                var current = await _eventService.GetByIdAsync(id);
                return View(current.Data);
            }

            TempData["Success"] = "Event updated successfully.";
            return RedirectToAction(nameof(Index));
        }
        finally { imageStream?.Dispose(); }
    }

    public async Task<IActionResult> Details(Guid id)
    {
        if (!await _eventAuth.CanAccessEventAsync(id))
            return Forbid();
        var result = await _eventService.GetByIdAsync(id);
        if (!result.Success) return NotFound();
        return View(result.Data);
    }

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Policy = PolicyNames.OrgOwner)]
    public async Task<IActionResult> Delete(Guid id)
    {
        if (!await _eventAuth.CanManageEventAsync(id))
            return Forbid();

        var result = await _eventService.DeleteAsync(id);

        if (Request.Headers.XRequestedWith == "XMLHttpRequest")
        {
            if (!result.Success)
                return BadRequest(new { success = false, message = result.Message });
            return Ok(new { success = true, message = result.Message });
        }

        TempData[result.Success ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Index));
    }

    private static bool ValidateImage(IFormFile? image, out string? error)
    {
        error = null;
        if (image is not { Length: > 0 }) return true;
        if (image.Length > MaxImageSize) { error = "Ảnh nền quá lớn. Tối đa 5MB."; return false; }
        if (!IsValidImageExtension(image.FileName)) { error = "Định dạng ảnh không hợp lệ. Chỉ chấp nhận PNG, JPG, WEBP."; return false; }
        return true;
    }
}
