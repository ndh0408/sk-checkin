using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Audit;

namespace SKCheckin.Web.Controllers;

[Authorize(Policy = PolicyNames.OrgOwner)]
public class AuditController : Controller
{
    private readonly IAuditService _auditService;

    public AuditController(IAuditService auditService) => _auditService = auditService;

    public IActionResult Index() => View();

    [HttpGet("api/audit")]
    public async Task<IActionResult> GetAll(
        int page = 1, int pageSize = 50,
        string? actionType = null, string? userName = null,
        DateTime? fromDate = null, DateTime? toDate = null)
    {
        var result = await _auditService.GetAllAsync(page, pageSize, actionType, userName, fromDate, toDate);
        return Ok(new { success = true, data = result.Data, totalCount = result.TotalCount, page = result.Page, pageSize = result.PageSize, totalPages = result.TotalPages });
    }

    [HttpGet("api/audit/entity/{entityType}/{entityId}")]
    [Authorize(Policy = PolicyNames.OrgMember)]
    public async Task<IActionResult> GetEntityHistory(string entityType, string entityId)
    {
        var result = await _auditService.GetEntityHistoryAsync(entityType, entityId);
        return Ok(new { success = true, data = result.Data });
    }

    /// <summary>
    /// Current user's activity feed — every action I performed. Any authenticated user
    /// can see their own history. Overrides the class-level OrgOwner policy with AllowAnonymous
    /// then re-verifies auth via ICurrentUserService.
    /// </summary>
    [HttpGet("api/audit/my")]
    [AllowAnonymous]
    public async Task<IActionResult> GetMyActivity(
        [FromServices] Application.Contracts.Services.ICurrentUserService currentUser,
        int page = 1, int pageSize = 50,
        string? actionType = null,
        DateTime? fromDate = null, DateTime? toDate = null)
    {
        if (!currentUser.IsAuthenticated || !currentUser.UserId.HasValue) return Unauthorized();
        var result = await _auditService.GetAllAsync(page, pageSize, actionType, null, fromDate, toDate, currentUser.UserId);
        return Ok(new { success = true, data = result.Data, totalCount = result.TotalCount, page = result.Page, pageSize = result.PageSize, totalPages = result.TotalPages });
    }

    /// <summary>
    /// Streams the filtered audit log as CSV. Pulls pages of 500 from the service until
    /// the full range is written so it works for large result sets without loading everything
    /// into memory at once.
    /// </summary>
    [HttpGet("api/audit/export")]
    public async Task<IActionResult> ExportCsv(
        string? actionType = null, string? userName = null,
        DateTime? fromDate = null, DateTime? toDate = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Timestamp,User,Action,Event,Detail,IpAddress");

        const int batch = 500;
        int page = 1;
        while (true)
        {
            var result = await _auditService.GetAllAsync(page, batch, actionType, userName, fromDate, toDate);
            var rows = result.Data?.ToList();
            if (rows == null || rows.Count == 0) break;

            foreach (var log in rows)
            {
                sb.Append(CsvField(log.Timestamp)).Append(',');
                sb.Append(CsvField(log.UserName)).Append(',');
                sb.Append(CsvField(log.ActionName)).Append(',');
                sb.Append(CsvField(log.EventName)).Append(',');
                sb.Append(CsvField(log.Detail)).Append(',');
                sb.Append(CsvField(log.IpAddress));
                sb.AppendLine();
            }

            if (rows.Count < batch) break;
            page++;
        }

        // UTF-8 BOM so Excel opens Vietnamese characters correctly.
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        var fileName = $"audit_log_{DateTime.UtcNow:yyyyMMdd_HHmmss}.csv";
        return File(bytes, "text/csv", fileName);
    }

    private static string CsvField(object? value)
    {
        if (value is null) return "";
        var s = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        if (s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0)
            s = "\"" + s.Replace("\"", "\"\"") + "\"";
        return s;
    }
}
