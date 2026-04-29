namespace SKCheckin.Application.Common;

/// <summary>
/// Centralized business rule constants. Single source of truth for all magic numbers.
/// </summary>
public static class BusinessRules
{
    // Authentication
    public const int MaxFailedLoginAttempts = 5;
    public const int LockoutMinutes = 15;
    public const int RefreshTokenDays = 7;
    public const int ResetTokenHours = 1;

    // User management
    public const int InvitationTokenDays = 7;

    // Check-in
    public const int UndoCheckinMinutes = 30;
    public const int DefaultCheckinStartHoursBefore = 2;
    public const int DefaultCheckinEndHoursAfter = 24;

    // Guest management
    public const int MaxGuestsPerImport = 2000;
    public const int MaxBulkOperationSize = 500;
    public const int MaxBulkCreateLines = 200;

    // Export & Cleanup
    public const int ExportBatchSize = 5000;
    // Hard ceiling on guests-per-export to prevent OOM. At ~10 KB/QR PNG this caps
    // the QR ZIP at ~150 MB, the Excel workbook at a few MB. Tune via config if a
    // future event requires larger but the path then needs streaming, not buffer.
    public const int MaxGuestsPerExport = 15000;
    public const int ExportFileRetentionDays = 7;
    public const int CompletedJobRetentionDays = 30;
}

/// <summary>
/// Helpers shared between import + export to avoid CSV/Excel formula-injection
/// payloads round-tripping through the system.
/// </summary>
public static class CsvSafe
{
    /// <summary>
    /// Escape a cell value for safe insertion into Excel/CSV. Excel interprets cells
    /// starting with =, +, -, @, TAB, or CR as formulas (HYPERLINK, DDE, cmd|...).
    /// Prefixing with a single quote forces text mode without altering display
    /// outside the formula bar. Null and empty strings pass through unchanged.
    /// </summary>
    public static string? Sanitize(string? value)
    {
        if (string.IsNullOrEmpty(value)) return value;
        var first = value[0];
        if (first == '=' || first == '+' || first == '-' || first == '@'
            || first == '\t' || first == '\r' || first == '\n')
        {
            return "'" + value;
        }
        return value;
    }
}
