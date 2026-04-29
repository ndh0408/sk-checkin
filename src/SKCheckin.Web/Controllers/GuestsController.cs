using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Events;
using SKCheckin.Application.Features.Guests;
using SKCheckin.Application.Features.Guests.DTOs;
using SKCheckin.Web.Filters;

namespace SKCheckin.Web.Controllers;

[Authorize(Policy = PolicyNames.OrgMember)]
[ServiceFilter(typeof(EventAccessFilter))]
[Route("Guests/{eventId:guid}")]
public class GuestsController : Controller
{
    private readonly IGuestService _guestService;
    private readonly IEventService _eventService;
    private readonly IGuestExportService _exportService;
    private readonly IGuestImportService _importService;

    public GuestsController(IGuestService guestService, IEventService eventService, IGuestExportService exportService, IGuestImportService importService)
    {
        _guestService = guestService;
        _eventService = eventService;
        _exportService = exportService;
        _importService = importService;
    }

    private async Task LoadEventToViewBag(Guid eventId)
    {
        var eventResult = await _eventService.GetByIdAsync(eventId);
        if (eventResult.Success) ViewBag.Event = eventResult.Data;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(Guid eventId)
    {
        var eventResult = await _eventService.GetByIdAsync(eventId);
        ViewBag.EventId = eventId;
        ViewBag.EventName = eventResult.Data?.EventName;
        return View();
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
        request = request with { EventId = eventId };

        if (!ModelState.IsValid)
        {
            await LoadEventToViewBag(eventId);
            ViewBag.EventId = eventId;
            return View(request);
        }

        var result = await _guestService.CreateAsync(request);
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Message ?? "Không thể thêm khách mời.");
            await LoadEventToViewBag(eventId);
            ViewBag.EventId = eventId;
            return View(request);
        }

        TempData["Success"] = "Thêm khách mời thành công.";
        return RedirectToAction(nameof(Index), new { eventId });
    }

    [HttpPost("BulkCreate")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BulkCreate(Guid eventId, BulkCreateGuestRequest request)
    {
        var result = await _importService.BulkCreateFromTextAsync(eventId, request.NamesText, request.SlotCount);
        if (!result.Success)
            return Json(new { success = false, message = result.Message });

        return Json(new { success = true, count = result.Data!.SuccessCount, errors = result.Data.Errors });
    }

    [HttpGet("Details/{id:guid}")]
    public async Task<IActionResult> Details(Guid eventId, Guid id)
    {
        await LoadEventToViewBag(eventId);
        ViewBag.EventId = eventId;

        var result = await _guestService.GetByIdAsync(id);
        if (!result.Success || result.Data!.EventId != eventId) return NotFound();
        return View(result.Data);
    }

    [HttpGet("Edit/{id:guid}")]
    public async Task<IActionResult> Edit(Guid eventId, Guid id)
    {
        await LoadEventToViewBag(eventId);
        ViewBag.EventId = eventId;

        var result = await _guestService.GetByIdAsync(id);
        if (!result.Success || result.Data!.EventId != eventId) return NotFound();
        return View(result.Data);
    }

    [HttpPost("Edit/{id:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid eventId, Guid id, UpdateGuestRequest request)
    {
        // Prevent cross-event IDOR: verify guest belongs to the route eventId
        var existing = await _guestService.GetByIdAsync(id);
        if (!existing.Success || existing.Data!.EventId != eventId)
            return NotFound();

        if (!ModelState.IsValid)
        {
            await LoadEventToViewBag(eventId);
            ViewBag.EventId = eventId;
            return View(existing.Data);
        }

        var result = await _guestService.UpdateAsync(id, request);
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Message ?? "Không thể cập nhật khách mời.");
            await LoadEventToViewBag(eventId);
            ViewBag.EventId = eventId;
            var current = await _guestService.GetByIdAsync(id);
            return View(current.Data);
        }

        TempData["Success"] = "Cập nhật khách mời thành công.";
        return RedirectToAction(nameof(Index), new { eventId });
    }

    [HttpPost("Delete/{id:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid eventId, Guid id)
    {
        // Prevent cross-event IDOR: verify guest belongs to the route eventId
        var existing = await _guestService.GetByIdAsync(id);
        if (!existing.Success || existing.Data!.EventId != eventId)
        {
            TempData["Error"] = "Không tìm thấy khách mời trong sự kiện này.";
            return RedirectToAction(nameof(Index), new { eventId });
        }

        var result = await _guestService.DeleteAsync(id);
        if (!result.Success)
            TempData["Error"] = result.Message ?? "Không thể xóa khách mời.";
        else
            TempData["Success"] = "Xóa khách mời thành công.";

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
        var result = await _importService.ImportFromFileAsync(eventId, stream, file.FileName, columnMappings);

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

    [HttpPost("ExportGuests")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExportGuests(Guid eventId)
    {
        var result = await _exportService.ExportToExcelAsync(eventId);
        if (!result.Success)
        {
            TempData["Error"] = result.Message;
            return RedirectToAction(nameof(Index), new { eventId });
        }

        return File(result.Data!, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"guests_{eventId:N}.xlsx");
    }

    [HttpPost("DownloadAllQr")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DownloadAllQr(Guid eventId)
    {
        var result = await _exportService.ExportQrZipAsync(eventId);
        if (!result.Success)
        {
            TempData["Error"] = result.Message;
            return RedirectToAction(nameof(Index), new { eventId });
        }

        return File(result.Data!, "application/zip", $"QR_codes_{eventId:N}.zip");
    }

    [HttpPost("ExportCheckinReport")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExportCheckinReport(Guid eventId)
    {
        var result = await _exportService.ExportCheckinReportAsync(eventId);
        if (!result.Success)
        {
            TempData["Error"] = result.Message;
            return RedirectToAction(nameof(Index), new { eventId });
        }

        return File(result.Data!, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"checkin_report_{eventId:N}.xlsx");
    }
}
