using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Guests;
using SKCheckin.Domain.Interfaces;
using SKCheckin.Web.Filters;

namespace SKCheckin.Web.Controllers.Api;

[ApiController]
[Route("api/guests")]
[Authorize(Policy = "Viewer")]
[ServiceFilter(typeof(EventAccessFilter))]
public class GuestsApiController : ControllerBase
{
    private readonly IGuestService _guestService;
    private readonly IQrCodeService _qrService;
    private readonly IUnitOfWork _uow;

    private static readonly string[] AllowedImportExtensions = { ".xlsx", ".xls", ".csv" };
    private const long MaxImportFileSize = 10 * 1024 * 1024; // 10MB

    public GuestsApiController(IGuestService guestService, IQrCodeService qrService, IUnitOfWork uow)
    {
        _guestService = guestService;
        _qrService = qrService;
        _uow = uow;
    }

    [HttpGet("by-event")]
    public async Task<IActionResult> ByEvent(
        [FromQuery] Guid eventId,
        [FromQuery] int page = 1,
        [FromQuery] int size = 20,
        [FromQuery] string? search = null,
        [FromQuery] string? group = null,
        [FromQuery] string? status = null)
    {
        if (size > 5000) size = 5000;
        var result = await _guestService.GetByEventAsync(eventId, page, size, search, group, status);
        return Ok(new
        {
            success = result.Success,
            data = result.Data,
            totalCount = result.TotalCount,
            page = result.Page,
            pageSize = result.PageSize,
            totalPages = result.TotalPages
        });
    }

    [HttpPost("import")]
    [Authorize(Policy = "Operator")]
    public async Task<IActionResult> Import([FromQuery] Guid eventId, IFormFile file, [FromForm] Dictionary<string, string>? columnMappings = null)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { success = false, message = "No file provided." });

        if (file.Length > MaxImportFileSize)
            return BadRequest(new { success = false, message = "File too large. Maximum 10MB." });

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AllowedImportExtensions.Contains(ext))
            return BadRequest(new { success = false, message = "Invalid file type. Use .xlsx, .xls, or .csv" });

        using var stream = file.OpenReadStream();
        var result = await _guestService.ImportFromFileAsync(eventId, stream, file.FileName, columnMappings);

        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message, errors = result.Errors });

        return Ok(new { success = true, data = result.Data });
    }

    [HttpPost("generate-qr")]
    [Authorize(Policy = "Operator")]
    public async Task<IActionResult> GenerateQr([FromQuery] Guid eventId, [FromBody] List<Guid>? guestIds = null)
    {
        var result = await _guestService.GenerateQrCodesAsync(eventId, guestIds);
        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message });

        return Ok(new { success = true, count = result.Data });
    }

    [HttpGet("qr-image")]
    public async Task<IActionResult> QrImage([FromQuery] Guid guestId)
    {
        var guest = await _uow.Guests.GetByIdAsync(guestId);
        if (guest == null || string.IsNullOrEmpty(guest.QrToken))
            return NotFound(new { success = false, message = "QR not generated for this guest." });

        var imageBytes = _qrService.GenerateQrImage(guest.QrToken);
        return File(imageBytes, "image/png");
    }
}
