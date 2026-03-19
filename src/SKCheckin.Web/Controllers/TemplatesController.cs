using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Features.Templates;
using SKCheckin.Application.Features.Templates.DTOs;

namespace SKCheckin.Web.Controllers;

[Authorize]
public class TemplatesController : Controller
{
    private readonly ITemplateService _templateService;

    public TemplatesController(ITemplateService templateService)
    {
        _templateService = templateService;
    }

    public async Task<IActionResult> Index(Guid? eventId = null)
    {
        var result = await _templateService.GetAllAsync(eventId);
        ViewBag.EventId = eventId;
        if (!result.Success) return View(new List<TemplateListDto>());
        return View(result.Data);
    }

    [HttpGet]
    public IActionResult Upload()
    {
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Upload(IFormFile file, UploadTemplateRequest request)
    {
        if (file == null || file.Length == 0)
        {
            ModelState.AddModelError(string.Empty, "Please select a file to upload.");
            return View();
        }

        if (file.Length > 100 * 1024 * 1024) // 100MB for PSD files
        {
            ModelState.AddModelError(string.Empty, "File too large. Maximum 100MB.");
            return View();
        }

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext is not ".psd" and not ".psb" and not ".png" and not ".jpg" and not ".jpeg")
        {
            ModelState.AddModelError(string.Empty, "Invalid file type. Use .psd, .psb, .png, or .jpg");
            return View();
        }

        using var stream = file.OpenReadStream();
        var result = await _templateService.UploadAsync(stream, file.FileName, request);

        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Message ?? "Failed to upload template.");
            return View();
        }

        TempData["Success"] = "Template uploaded successfully.";
        return RedirectToAction(nameof(Edit), new { id = result.Data!.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(Guid id)
    {
        var templateResult = await _templateService.GetByIdAsync(id);
        if (!templateResult.Success) return NotFound();

        var mappingsResult = await _templateService.GetMappingsAsync(id);

        ViewBag.Template = templateResult.Data;
        ViewBag.Mappings = mappingsResult.Success ? mappingsResult.Data : new List<TemplateMappingDto>();

        return View(templateResult.Data);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveMappings([FromBody] SaveMappingsRequest request)
    {
        var result = await _templateService.SaveMappingsAsync(request);
        if (!result.Success)
            return Json(new { success = false, message = result.Message ?? "Failed to save mappings." });

        return Json(new { success = true, message = "Mappings saved successfully." });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var result = await _templateService.DeleteAsync(id);
        if (!result.Success)
            TempData["Error"] = result.Message ?? "Failed to delete template.";
        else
            TempData["Success"] = "Template deleted successfully.";

        return RedirectToAction(nameof(Index));
    }
}
