using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Features.Events;
using SKCheckin.Application.Features.Export;
using SKCheckin.Application.Features.Export.DTOs;
using SKCheckin.Application.Features.Templates;

namespace SKCheckin.Web.Controllers;

[Authorize]
public class ExportController : Controller
{
    private readonly IExportService _exportService;
    private readonly IEventService _eventService;
    private readonly ITemplateService _templateService;

    public ExportController(IExportService exportService, IEventService eventService, ITemplateService templateService)
    {
        _exportService = exportService;
        _eventService = eventService;
        _templateService = templateService;
    }

    public async Task<IActionResult> Index(Guid eventId)
    {
        var eventResult = await _eventService.GetByIdAsync(eventId);
        if (!eventResult.Success) return NotFound();

        var templatesResult = await _templateService.GetAllAsync(eventId);
        var jobsResult = await _exportService.GetJobsByEventAsync(eventId);

        ViewBag.Event = eventResult.Data;
        ViewBag.Templates = templatesResult.Success ? templatesResult.Data : new List<Application.Features.Templates.DTOs.TemplateListDto>();
        ViewBag.Jobs = jobsResult.Success ? jobsResult.Data : new List<ExportJobDto>();

        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Start([FromBody] ExportRequest request)
    {
        var result = await _exportService.StartExportAsync(request);
        if (!result.Success)
            return Json(new { success = false, message = result.Message });

        return Json(new { success = true, data = result.Data });
    }

    [HttpGet]
    public async Task<IActionResult> Status(Guid jobId)
    {
        var result = await _exportService.GetJobStatusAsync(jobId);
        if (!result.Success)
            return Json(new { success = false, message = result.Message });

        return Json(new { success = true, data = result.Data });
    }

    [HttpGet]
    public async Task<IActionResult> Download(Guid jobId)
    {
        var pathResult = await _exportService.GetDownloadPathAsync(jobId);
        if (!pathResult.Success)
            return NotFound(pathResult.Message);

        var filePath = Path.GetFullPath(pathResult.Data!);
        var uploadsBase = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads"));
        if (!filePath.StartsWith(uploadsBase, StringComparison.OrdinalIgnoreCase))
            return BadRequest("Invalid file path.");

        if (!System.IO.File.Exists(filePath))
            return NotFound("Export file not found.");

        var fileName = Path.GetFileName(filePath);
        var contentType = fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            ? "application/zip"
            : "application/octet-stream";

        return PhysicalFile(filePath, contentType, fileName);
    }
}
