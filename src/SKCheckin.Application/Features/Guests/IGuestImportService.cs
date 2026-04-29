using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Guests.DTOs;

namespace SKCheckin.Application.Features.Guests;

public interface IGuestImportService
{
    Task<Result<ImportPreviewResult>> PreviewFromFileAsync(Guid eventId, Stream fileStream, string fileName);

    Task<Result<GuestImportResult>> ImportFromFileAsync(Guid eventId, Stream fileStream, string fileName, Dictionary<string, string>? columnMappings = null);

    /// <summary>
    /// Dry-run version: parses + validates the file exactly like ImportFromFileAsync but
    /// does NOT write to the database. Returns per-row errors plus a list of rows that
    /// match existing guests (duplicate warning) so the user can decide before committing.
    /// </summary>
    Task<Result<ImportDryRunResult>> DryRunFromFileAsync(Guid eventId, Stream fileStream, string fileName, Dictionary<string, string>? columnMappings = null);

    Task<Result<BulkCreateResult>> BulkCreateFromTextAsync(Guid eventId, string namesText, int defaultSlotCount = 1);
}

public record BulkCreateResult(int SuccessCount, List<BulkCreateError> Errors);
public record BulkCreateError(int Row, string Message);

public record ImportDryRunResult(
    int TotalRows,
    int ValidRows,
    int ErrorRows,
    int DuplicateRows,
    List<ImportError> Errors,
    List<ImportDuplicate> Duplicates
);

public record ImportDuplicate(int Row, string ImportedName, string ExistingGuestCode, string ExistingGuestName);

public record ImportPreviewResult(
    List<string> Columns,
    List<Dictionary<string, string>> SampleRows,
    int TotalRows
);
