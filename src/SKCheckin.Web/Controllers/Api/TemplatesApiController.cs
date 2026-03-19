using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Features.Templates;

namespace SKCheckin.Web.Controllers.Api;

[ApiController]
[Route("api/templates")]
[Authorize(Policy = "Operator")]
public class TemplatesApiController : ControllerBase
{
    private readonly ITemplateService _templateService;

    public TemplatesApiController(ITemplateService templateService)
    {
        _templateService = templateService;
    }

    [HttpGet("{id}/file")]
    public async Task<IActionResult> GetFile(Guid id)
    {
        var result = await _templateService.GetByIdAsync(id);
        if (!result.Success || result.Data == null)
            return NotFound(new { success = false, message = "Template not found." });

        var filePath = Path.GetFullPath(result.Data.FilePath);
        var uploadsBase = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads"));
        if (!filePath.StartsWith(uploadsBase, StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { success = false, message = "Invalid file path." });

        if (!System.IO.File.Exists(filePath))
            return NotFound(new { success = false, message = "Template file not found on disk." });

        var contentType = Path.GetExtension(filePath).ToLowerInvariant() switch
        {
            ".psd" or ".psb" => "application/octet-stream",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            _ => "application/octet-stream"
        };

        return PhysicalFile(filePath, contentType, result.Data.OriginalFileName);
    }

    [HttpGet("{id}/mappings")]
    public async Task<IActionResult> GetMappings(Guid id)
    {
        var result = await _templateService.GetMappingsAsync(id);
        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message });

        return Ok(new { success = true, data = result.Data });
    }
}
