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
    public const int ExportFileRetentionDays = 7;
    public const int CompletedJobRetentionDays = 30;
}
