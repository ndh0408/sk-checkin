using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Guests;
using SKCheckin.Application.Features.Guests.DTOs;
using SKCheckin.Web.Filters;

namespace SKCheckin.Web.Controllers.Api;

[ApiController]
[Route("api/guests")]
[Authorize(Policy = PolicyNames.OrgMember)]
[ServiceFilter(typeof(EventAccessFilter))]
public class GuestsApiController : ControllerBase
{
    private readonly IGuestService _guestService;
    private readonly IEventAuthorizationService _eventAuth;
    private readonly IRealtimeNotificationService _notifications;
    private readonly IGuestImportService _importService;

    public GuestsApiController(IGuestService guestService, IEventAuthorizationService eventAuth, IRealtimeNotificationService notifications, IGuestImportService importService)
    {
        _guestService = guestService;
        _eventAuth = eventAuth;
        _notifications = notifications;
        _importService = importService;
    }

    [HttpGet("by-event")]
    [EventScoped]
    public async Task<IActionResult> ByEvent(
        [FromQuery] Guid eventId,
        [FromQuery] int page = 1,
        [FromQuery] int size = 20,
        [FromQuery] string? search = null,
        [FromQuery] string? group = null,
        [FromQuery] string? status = null,
        [FromQuery] string? sortBy = null,
        [FromQuery] bool sortDesc = false,
        [FromQuery] DateTime? checkinFrom = null,
        [FromQuery] DateTime? checkinTo = null)
    {
        // Cap page size to prevent DoS via giant single-call pulls.
        // For bulk export use /api/guests/export which streams via a background job.
        if (size > 200) size = 200;
        if (size < 1) size = 20;
        var result = await _guestService.GetByEventAsync(eventId, page, size, search, group, status, sortBy, sortDesc, checkinFrom, checkinTo);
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
    [EventScoped(minimumRole: SKCheckin.Domain.Enums.EventRole.Operator)]
    public async Task<IActionResult> Import([FromQuery] Guid eventId, IFormFile file, [FromForm] Dictionary<string, string>? columnMappings = null)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { success = false, message = "No file provided." });

        if (file.Length > 10 * 1024 * 1024)
            return BadRequest(new { success = false, message = "File too large. Maximum 10MB." });

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext is not ".xlsx" and not ".xls" and not ".csv")
            return BadRequest(new { success = false, message = "Invalid file type. Use .xlsx, .xls, or .csv" });

        using var stream = file.OpenReadStream();
        var result = await _importService.ImportFromFileAsync(eventId, stream, file.FileName, columnMappings);

        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message, errors = result.Errors });

        return Ok(new { success = true, data = result.Data });
    }

    [HttpPost("import-preview")]
    [EventScoped(minimumRole: SKCheckin.Domain.Enums.EventRole.Operator)]
    public async Task<IActionResult> ImportPreview([FromQuery] Guid eventId, IFormFile file)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { success = false, message = "No file provided." });

        if (file.Length > 10 * 1024 * 1024)
            return BadRequest(new { success = false, message = "File too large. Maximum 10MB." });

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext is not ".xlsx" and not ".xls" and not ".csv")
            return BadRequest(new { success = false, message = "Invalid file type. Use .xlsx, .xls, or .csv" });

        using var stream = file.OpenReadStream();
        var result = await _importService.PreviewFromFileAsync(eventId, stream, file.FileName);
        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message });

        return Ok(new { success = true, data = result.Data });
    }

    /// <summary>
    /// Validate a file WITHOUT committing. Returns row count, errors, and duplicate warnings
    /// (case-insensitive FullName match against existing guests in the same event).
    /// UI shows these before the user clicks the real "Import" button.
    /// </summary>
    [HttpPost("import-dry-run")]
    [EventScoped(minimumRole: SKCheckin.Domain.Enums.EventRole.Operator)]
    public async Task<IActionResult> ImportDryRun([FromQuery] Guid eventId, IFormFile file, [FromForm] Dictionary<string, string>? columnMappings = null)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { success = false, message = "No file provided." });
        if (file.Length > 10 * 1024 * 1024)
            return BadRequest(new { success = false, message = "File too large. Maximum 10MB." });

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext is not ".xlsx" and not ".xls" and not ".csv")
            return BadRequest(new { success = false, message = "Invalid file type. Use .xlsx, .xls, or .csv" });

        using var stream = file.OpenReadStream();
        var result = await _importService.DryRunFromFileAsync(eventId, stream, file.FileName, columnMappings);
        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message });

        return Ok(new { success = true, data = result.Data });
    }

    [HttpPost("generate-qr")]
    [EventScoped(minimumRole: SKCheckin.Domain.Enums.EventRole.Operator)]
    public async Task<IActionResult> GenerateQr([FromQuery] Guid eventId, [FromBody] List<Guid>? guestIds = null)
    {
        var result = await _guestService.GenerateQrCodesAsync(eventId, guestIds);
        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message });

        return Ok(new { success = true, count = result.Data });
    }

    [HttpPost("update-seat")]
    // Seat assignments are an organizing task, not a scanning task. Tightening from
    // Scanner (NhanVien-allowed) to OrgMember + per-event Operator. Keeps Operator/Admin
    // and locks NhanVien out, even if they hold a per-event row.
    [Authorize(AuthenticationSchemes = AuthSchemes.CookiesAndBearer, Policy = PolicyNames.OrgMember)]
    [EventScoped(minimumRole: SKCheckin.Domain.Enums.EventRole.Operator)]
    public async Task<IActionResult> UpdateSeat([FromBody] UpdateSeatRequest request)
    {
        var result = await _guestService.UpdateSeatAsync(request.EventId, request.GuestId, request.SeatNumber);
        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message });

        var guest = await _guestService.GetByIdAsync(request.GuestId);
        if (guest.Success)
            await _notifications.BroadcastSeatUpdateAsync(guest.Data!.EventId, new { guestId = request.GuestId, seatNumber = guest.Data.SeatNumber, fullName = guest.Data.FullName });

        return Ok(new { success = true, guestId = request.GuestId, seatNumber = guest.Data?.SeatNumber });
    }

    [HttpGet("qr-image")]
    [EventScoped]
    public async Task<IActionResult> QrImage([FromQuery] Guid eventId, [FromQuery] Guid guestId)
    {
        var result = await _guestService.GetQrImageAsync(eventId, guestId);
        if (!result.Success)
            return NotFound(new { success = false, message = result.Message });

        return File(result.Data!, "image/png");
    }

    [HttpGet("not-checked-in")]
    [EventScoped]
    public async Task<IActionResult> NotCheckedIn([FromQuery] Guid eventId, [FromQuery] string? search = null)
    {
        var result = await _guestService.GetNotCheckedInAsync(eventId, search);
        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message });
        return Ok(new { success = true, data = result.Data, count = result.Data!.Count });
    }

    [HttpPost("walk-in")]
    // Walk-in creates a new guest. Restricted to OrgMember (no NhanVien) AND per-event Staff
    // so a scanner-only role cannot inflate guest counts. Scanner staff with EventRole.Staff
    // are still in OrgMember? No — Scanner policy is broader. Keep separate auth per layer.
    [Authorize(AuthenticationSchemes = AuthSchemes.CookiesAndBearer, Policy = PolicyNames.OrgMember)]
    [ServiceFilter(typeof(IdempotencyFilter))]
    [EventScoped(minimumRole: SKCheckin.Domain.Enums.EventRole.Staff)]
    public async Task<IActionResult> WalkIn([FromBody] WalkInRequest request)
    {
        var result = await _guestService.WalkInAsync(request.EventId, request.FullName, request.SlotCount);
        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message });
        return Ok(new { success = true, data = result.Data });
    }

    [HttpPost("cancel")]
    [ServiceFilter(typeof(IdempotencyFilter))]
    [EventScoped(minimumRole: SKCheckin.Domain.Enums.EventRole.Operator)]
    public async Task<IActionResult> CancelGuest([FromBody] CancelGuestRequest request)
    {
        var result = await _guestService.CancelGuestAsync(request.EventId, request.GuestId);
        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message });
        return Ok(new { success = true, message = result.Message });
    }
    [HttpPost("bulk-delete")]
    [ServiceFilter(typeof(IdempotencyFilter))]
    [EventScoped(minimumRole: SKCheckin.Domain.Enums.EventRole.Admin)]
    public async Task<IActionResult> BulkDelete([FromBody] BulkGuestRequest request)
    {
        var result = await _guestService.BulkDeleteAsync(request.EventId, request.GuestIds);
        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message });
        return Ok(new { success = true, count = result.Data, message = result.Message });
    }

    [HttpPost("bulk-cancel")]
    [ServiceFilter(typeof(IdempotencyFilter))]
    [EventScoped(minimumRole: SKCheckin.Domain.Enums.EventRole.Admin)]
    public async Task<IActionResult> BulkCancel([FromBody] BulkGuestRequest request)
    {
        var result = await _guestService.BulkCancelAsync(request.EventId, request.GuestIds);
        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message });
        return Ok(new { success = true, count = result.Data, message = result.Message });
    }

    [HttpPost("bulk-update-group")]
    [ServiceFilter(typeof(IdempotencyFilter))]
    [EventScoped(minimumRole: SKCheckin.Domain.Enums.EventRole.Operator)]
    public async Task<IActionResult> BulkUpdateGroup([FromBody] BulkUpdateGroupRequest request)
    {
        var result = await _guestService.BulkUpdateGroupAsync(request.EventId, request.GuestIds, request.NewGroup);
        if (!result.Success)
            return BadRequest(new { success = false, message = result.Message });
        return Ok(new { success = true, count = result.Data, message = result.Message });
    }
}

public record WalkInRequest(Guid EventId, string FullName, int SlotCount = 1);
public record CancelGuestRequest(Guid EventId, Guid GuestId);
public record BulkGuestRequest(Guid EventId, List<Guid> GuestIds);
public record BulkUpdateGroupRequest(Guid EventId, List<Guid> GuestIds, string? NewGroup);
