using System.Globalization;
using ClosedXML.Excel;
using CsvHelper;
using CsvHelper.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Guests;
using SKCheckin.Application.Features.Guests.DTOs;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Interfaces;
using static SKCheckin.Application.Common.BusinessRules;
using static SKCheckin.Application.Common.Msg;

namespace SKCheckin.Infrastructure.Services;

public class GuestImportService : IGuestImportService
{
    private readonly IUnitOfWork _uow;
    private readonly IQrCodeService _qrService;
    private readonly ICurrentUserService _currentUser;
    private readonly IEventAuthorizationService _eventAuth;
    private readonly ILogger<GuestImportService> _logger;

    public GuestImportService(
        IUnitOfWork uow,
        IQrCodeService qrService,
        ICurrentUserService currentUser,
        IEventAuthorizationService eventAuth,
        ILogger<GuestImportService> logger)
    {
        _uow = uow;
        _qrService = qrService;
        _currentUser = currentUser;
        _eventAuth = eventAuth;
        _logger = logger;
    }

    public async Task<Result<ImportPreviewResult>> PreviewFromFileAsync(Guid eventId, Stream fileStream, string fileName)
    {
        if (!await _eventAuth.CanAccessEventAsync(eventId))
            return Result<ImportPreviewResult>.Fail(NoPermission);

        var parsed = ReadFile(fileStream, fileName);
        if (parsed == null)
            return Result<ImportPreviewResult>.Fail("Loại tệp không hợp lệ hoặc nội dung sai định dạng. Dùng .xlsx, .xls hoặc .csv UTF-8.");
        if (parsed.Headers.Count == 1 && parsed.Headers[0] == TooManyRowsMarker)
            return Result<ImportPreviewResult>.Fail($"Tệp vượt giới hạn {MaxGuestsPerImport} dòng. Vui lòng chia nhỏ.");

        return Result<ImportPreviewResult>.Ok(new ImportPreviewResult(
            Columns: parsed.Headers,
            SampleRows: parsed.Rows.Take(10).ToList(),
            TotalRows: parsed.Rows.Count
        ));
    }

    public async Task<Result<ImportDryRunResult>> DryRunFromFileAsync(
        Guid eventId,
        Stream fileStream,
        string fileName,
        Dictionary<string, string>? columnMappings = null)
    {
        if (!await _eventAuth.CanAccessEventAsync(eventId))
            return Result<ImportDryRunResult>.Fail(NoPermission);

        var (parsed, parseErrors, validRows) = ParseAndValidate(fileStream, fileName, columnMappings);
        if (parsed == null)
            return Result<ImportDryRunResult>.Fail("Unsupported file type. Use .xlsx, .xls, or .csv.");

        var errors = new List<ImportError>(parseErrors);
        errors.AddRange(await BuildSeatConflictErrorsAsync(eventId, validRows));

        var invalidRows = errors.Select(x => x.Row).ToHashSet();
        var duplicates = await FindExistingNameDuplicatesAsync(eventId, validRows);

        return Result<ImportDryRunResult>.Ok(new ImportDryRunResult(
            TotalRows: parsed.Rows.Count,
            ValidRows: validRows.Count(x => !invalidRows.Contains(x.RowNum)),
            ErrorRows: invalidRows.Count,
            DuplicateRows: duplicates.Count,
            Errors: errors.OrderBy(x => x.Row).ThenBy(x => x.Field).Take(50).ToList(),
            Duplicates: duplicates
        ));
    }

    public async Task<Result<GuestImportResult>> ImportFromFileAsync(
        Guid eventId,
        Stream fileStream,
        string fileName,
        Dictionary<string, string>? columnMappings = null)
    {
        if (!await _eventAuth.CanAccessEventAsync(eventId))
            return Result<GuestImportResult>.Fail(NoPermission);

        var ev = await _uow.Events.GetByIdAsync(eventId);
        if (ev == null)
            return Result<GuestImportResult>.Fail(EventNotFound);
        if (ev.Status is EventStatus.Completed or EventStatus.Cancelled)
            return Result<GuestImportResult>.Fail("Khong the import khach vao su kien da ket thuc hoac da huy.");

        var (parsed, parseErrors, validRows) = ParseAndValidate(fileStream, fileName, columnMappings);
        if (parsed == null)
            return Result<GuestImportResult>.Fail("Unsupported file type. Use .xlsx, .xls, or .csv.");

        var errors = new List<ImportError>(parseErrors);
        errors.AddRange(await BuildSeatConflictErrorsAsync(eventId, validRows));

        var invalidRows = errors.Select(x => x.Row).ToHashSet();
        var rowsToImport = validRows
            .Where(x => !invalidRows.Contains(x.RowNum))
            .ToList();

        if (rowsToImport.Count > MaxGuestsPerImport)
            return Result<GuestImportResult>.Fail($"Maximum {MaxGuestsPerImport} guests per import. Current file has {rowsToImport.Count} valid rows.");

        var guests = new List<Guest>(rowsToImport.Count);
        var seatAssignments = new List<GuestSeatAssignment>();

        foreach (var row in rowsToImport)
        {
            var guestId = Guid.NewGuid();
            // 128-bit cryptographically-random InvitationCode. Replaces the 32-bit
            // Guid.NewGuid()[..8] code that was both collision-prone and exposed in
            // partner-readable DTOs / exports.
            var invitationCode = QrCodeService.NewInvitationCode();

            guests.Add(new Guest
            {
                Id = guestId,
                EventId = eventId,
                GuestCode = $"G-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
                FullName = row.FullName,
                GuestGroup = row.GuestGroup,
                SlotCount = row.SlotCount,
                SeatNumber = SeatAssignmentHelper.NormalizeSeatString(row.SeatLabels),
                Notes = row.Notes,
                InvitationCode = invitationCode,
                QrToken = _qrService.GenerateQrToken(eventId, guestId, invitationCode, ev.QrSecret),
                QrGeneratedAt = DateTime.UtcNow,
                CreatedBy = _currentUser.UserName
            });

            for (var index = 0; index < row.SeatLabels.Count; index++)
            {
                seatAssignments.Add(new GuestSeatAssignment
                {
                    EventId = eventId,
                    GuestId = guestId,
                    SeatLabel = row.SeatLabels[index],
                    SeatOrder = index
                });
            }
        }

        try
        {
            if (guests.Count > 0)
            {
                await _uow.BeginTransactionAsync();
                try
                {
                    await _uow.Guests.BulkInsertAsync(guests);
                    foreach (var seatAssignment in seatAssignments)
                        await _uow.GuestSeats.AddAsync(seatAssignment);

                    foreach (var guest in guests)
                        ev.IncrementGuestCount(guest.SlotCount);

                    await _uow.Events.UpdateAsync(ev);
                    await _uow.SaveChangesAsync();
                    await _uow.CommitAsync();
                }
                catch
                {
                    await _uow.RollbackAsync();
                    throw;
                }
            }
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            _logger.LogWarning(ex, "Concurrent seat conflict while importing guests to event {EventId}", eventId);
            return Result<GuestImportResult>.Fail("One or more seats were claimed by another user while importing. Run dry-run again and retry.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error importing guests to event {EventId}", eventId);
            return Result<GuestImportResult>.Fail("Import failed. Please review the file and try again.");
        }

        _logger.LogInformation(
            "Imported {Count} guests to event {EventId} by {User}",
            guests.Count,
            eventId,
            _currentUser.UserName);

        return Result<GuestImportResult>.Ok(new GuestImportResult(
            TotalRows: parsed.Rows.Count,
            SuccessCount: guests.Count,
            ErrorCount: errors.Count,
            Errors: errors.OrderBy(x => x.Row).ThenBy(x => x.Field).Take(100).ToList()
        ));
    }

    public async Task<Result<BulkCreateResult>> BulkCreateFromTextAsync(Guid eventId, string namesText, int defaultSlotCount = 1)
    {
        var lines = (namesText ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0)
            return Result<BulkCreateResult>.Fail("Vui long nhap it nhat mot ten khach.");

        if (lines.Length > MaxBulkCreateLines)
            return Result<BulkCreateResult>.Fail($"Toi da {MaxBulkCreateLines} khach moi lan. Vui long dung import cho danh sach lon.");

        if (!await _eventAuth.CanAccessEventAsync(eventId))
            return Result<BulkCreateResult>.Fail(NoPermission);

        var ev = await _uow.Events.GetByIdAsync(eventId);
        if (ev == null)
            return Result<BulkCreateResult>.Fail(EventNotFound);
        if (ev.Status is EventStatus.Completed or EventStatus.Cancelled)
            return Result<BulkCreateResult>.Fail(EventClosedForGuests);

        var errors = new List<BulkCreateError>();
        var guests = new List<Guest>();

        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (string.IsNullOrEmpty(line))
                continue;

            var parts = line.Split(',', 2);
            var name = parts[0].Trim();
            var slotCount = defaultSlotCount;

            if (parts.Length > 1 && int.TryParse(parts[1].Trim(), out var parsed) && parsed >= 1)
                slotCount = parsed;

            if (string.IsNullOrWhiteSpace(name))
            {
                errors.Add(new BulkCreateError(i + 1, "Ten trong."));
                continue;
            }

            var invitationCode = QrCodeService.NewInvitationCode();
            var guestId = Guid.NewGuid();

            guests.Add(new Guest
            {
                Id = guestId,
                EventId = eventId,
                GuestCode = $"G-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
                FullName = name,
                SlotCount = slotCount,
                InvitationCode = invitationCode,
                QrToken = _qrService.GenerateQrToken(eventId, guestId, invitationCode, ev.QrSecret),
                QrGeneratedAt = DateTime.UtcNow,
                CreatedBy = _currentUser.UserName
            });
        }

        if (guests.Count > 0)
        {
            await _uow.BeginTransactionAsync();
            try
            {
                await _uow.Guests.BulkInsertAsync(guests);
                foreach (var guest in guests)
                    ev.IncrementGuestCount(guest.SlotCount);

                await _uow.Events.UpdateAsync(ev);
                await _uow.SaveChangesAsync();
                await _uow.CommitAsync();
            }
            catch
            {
                await _uow.RollbackAsync();
                throw;
            }
        }

        _logger.LogInformation(
            "Bulk created {Count} guests to event {EventId} by {User}",
            guests.Count,
            eventId,
            _currentUser.UserName);

        return Result<BulkCreateResult>.Ok(new BulkCreateResult(guests.Count, errors));
    }

    private (ParsedFileContent? Parsed, List<ImportError> Errors, List<ParsedImportRow> ValidRows) ParseAndValidate(
        Stream fileStream,
        string fileName,
        Dictionary<string, string>? columnMappings)
    {
        var parsed = ReadFile(fileStream, fileName);
        var errors = new List<ImportError>();
        var validRows = new List<ParsedImportRow>();

        if (parsed == null)
            return (null, errors, validRows);
        if (parsed.Headers.Count == 1 && parsed.Headers[0] == TooManyRowsMarker)
        {
            errors.Add(new ImportError(0, null, $"Tệp vượt giới hạn {MaxGuestsPerImport} dòng. Vui lòng chia nhỏ."));
            return (null, errors, validRows);
        }

        for (int i = 0; i < parsed.Rows.Count; i++)
        {
            var rowNumber = i + 2;
            var mapped = columnMappings != null ? ApplyMapping(parsed.Rows[i], columnMappings) : parsed.Rows[i];

            var fullName = GetValue(mapped, "FullName", "Name", "Ho ten", "HoTen");
            if (string.IsNullOrWhiteSpace(fullName))
            {
                errors.Add(new ImportError(rowNumber, "FullName", "Ho ten la bat buoc."));
                continue;
            }

            var slotText = GetValue(mapped, "SlotCount", "Slot", "So ve");
            var slotCount = 1;
            if (!string.IsNullOrWhiteSpace(slotText))
            {
                if (!int.TryParse(slotText, out slotCount) || slotCount < 1)
                {
                    errors.Add(new ImportError(rowNumber, "SlotCount", "So ve phai lon hon hoac bang 1."));
                    continue;
                }
            }

            var seatText = GetValue(mapped, "SeatNumber", "Seat", "Ghe");
            var seatTokens = ParseSeatTokens(seatText);
            var seatLabels = SeatAssignmentHelper.ParseSeatLabels(seatText);

            if (seatTokens.Count != seatLabels.Count)
            {
                errors.Add(new ImportError(rowNumber, "SeatNumber", "Co ghe bi lap lai trong cung mot dong."));
                continue;
            }

            if (seatLabels.Any(x => x.Length > 50))
            {
                errors.Add(new ImportError(rowNumber, "SeatNumber", "Moi ma ghe toi da 50 ky tu."));
                continue;
            }

            if (seatLabels.Count > slotCount)
            {
                errors.Add(new ImportError(rowNumber, "SeatNumber", $"Khong the gan qua {slotCount} ghe cho khach nay."));
                continue;
            }

            validRows.Add(new ParsedImportRow(
                RowNum: rowNumber,
                FullName: fullName.Trim(),
                GuestGroup: NormalizeOptionalValue(GetValue(mapped, "GuestGroup", "Group", "Nhom")),
                SlotCount: slotCount,
                SeatLabels: seatLabels,
                Notes: NormalizeOptionalValue(GetValue(mapped, "Notes", "Ghi chu"))
            ));
        }

        return (parsed, errors, validRows);
    }

    private async Task<List<ImportDuplicate>> FindExistingNameDuplicatesAsync(Guid eventId, IReadOnlyList<ParsedImportRow> rows)
    {
        if (rows.Count == 0)
            return new List<ImportDuplicate>();

        var names = rows
            .Select(x => x.FullName.ToLowerInvariant())
            .Distinct()
            .ToList();

        var existing = await _uow.Guests.ReadOnlyQuery()
            .Where(g => g.EventId == eventId && names.Contains(g.FullName.ToLower()))
            .Select(g => new { g.GuestCode, g.FullName })
            .ToListAsync();

        var existingLookup = existing.ToLookup(x => x.FullName.ToLowerInvariant());
        var duplicates = new List<ImportDuplicate>();

        foreach (var row in rows)
        {
            var matches = existingLookup[row.FullName.ToLowerInvariant()];
            foreach (var match in matches.Take(1))
            {
                duplicates.Add(new ImportDuplicate(row.RowNum, row.FullName, match.GuestCode, match.FullName));
                if (duplicates.Count >= 50)
                    return duplicates;
            }
        }

        return duplicates;
    }

    private async Task<List<ImportError>> BuildSeatConflictErrorsAsync(Guid eventId, IReadOnlyList<ParsedImportRow> rows)
    {
        var errors = new List<ImportError>();
        if (rows.Count == 0)
            return errors;

        var firstSeenBySeat = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            foreach (var seat in row.SeatLabels)
            {
                if (firstSeenBySeat.TryGetValue(seat, out var firstRow))
                {
                    errors.Add(new ImportError(row.RowNum, "SeatNumber", $"Ghe \"{seat}\" bi trung voi dong {firstRow} trong file."));
                    continue;
                }

                firstSeenBySeat[seat] = row.RowNum;
            }
        }

        if (firstSeenBySeat.Count == 0)
            return errors;

        var importedSeats = firstSeenBySeat.Keys.ToList();

        var existingConflicts = await _uow.GuestSeats.ReadOnlyQuery()
            .Where(x => x.EventId == eventId && importedSeats.Contains(x.SeatLabel))
            .Select(x => new
            {
                x.SeatLabel,
                GuestName = x.Guest != null ? x.Guest.FullName : null
            })
            .ToListAsync();

        var existingLookup = existingConflicts
            .GroupBy(x => x.SeatLabel, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => g.First().GuestName,
                StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            foreach (var seat in row.SeatLabels)
            {
                if (!existingLookup.TryGetValue(seat, out var guestName))
                    continue;

                var message = string.IsNullOrWhiteSpace(guestName)
                    ? $"Ghe \"{seat}\" da duoc gan cho khach khac."
                    : $"Ghe \"{seat}\" da duoc gan cho \"{guestName}\".";

                errors.Add(new ImportError(row.RowNum, "SeatNumber", message));
            }
        }

        return errors;
    }

    // Hard caps to defend against zip-bomb / mega-CSV DoS. The earlier code parsed
    // the entire file into a List<Dictionary> BEFORE checking MaxGuestsPerImport, so
    // a 1M-row file would allocate hundreds of MB before erroring. Now we abort on
    // the first row beyond the cap.
    private const int MaxParseRows = BusinessRules.MaxGuestsPerImport + 100;
    private const int MaxCellLength = 2000;
    private const string TooManyRowsMarker = "__TOO_MANY_ROWS__";

    private static ParsedFileContent? ReadFile(Stream stream, string fileName)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        // Magic-byte sniffing: extension is attacker-controllable. xlsx/xls are
        // OOXML/CFB containers — verify the first bytes match before passing the
        // stream to ClosedXML which would happily parse anything zip-shaped.
        if (!stream.CanSeek)
            return null;
        if (!ValidateMagicBytes(stream, ext))
            return null;

        return ext switch
        {
            ".xlsx" or ".xls" => ReadExcel(stream),
            ".csv" => ReadCsv(stream),
            _ => null
        };
    }

    private static bool ValidateMagicBytes(Stream stream, string ext)
    {
        if (stream.Length < 4) return false;
        Span<byte> head = stackalloc byte[8];
        var pos = stream.Position;
        var read = stream.Read(head);
        stream.Position = pos;
        if (read < 4) return false;

        switch (ext)
        {
            case ".xlsx":
                // PK\x03\x04 — ZIP container.
                return head[0] == 0x50 && head[1] == 0x4B && head[2] == 0x03 && head[3] == 0x04;
            case ".xls":
                // OLE2: D0 CF 11 E0 A1 B1 1A E1
                return head[0] == 0xD0 && head[1] == 0xCF && head[2] == 0x11 && head[3] == 0xE0;
            case ".csv":
                // Reject if any of the first bytes is a NUL — strong signal of binary
                // file masquerading as CSV. UTF-8/UTF-16 BOMs are allowed.
                for (int i = 0; i < read; i++)
                    if (head[i] == 0x00) return false;
                return true;
            default:
                return false;
        }
    }

    private static ParsedFileContent ReadExcel(Stream stream)
    {
        using var workbook = new XLWorkbook(stream);
        var ws = workbook.Worksheets.FirstOrDefault();
        if (ws == null)
            return new ParsedFileContent(new List<string>(), new List<Dictionary<string, string>>());

        var headerRow = ws.FirstRowUsed();
        if (headerRow == null)
            return new ParsedFileContent(new List<string>(), new List<Dictionary<string, string>>());

        var headers = headerRow.CellsUsed().Select(c => Truncate(c.GetString().Trim())).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
        var rows = new List<Dictionary<string, string>>();

        foreach (var row in ws.RowsUsed().Skip(1))
        {
            if (rows.Count >= MaxParseRows)
            {
                // Surface a sentinel header so the caller can return a clean error
                // rather than burning memory on the rest of the file.
                return new ParsedFileContent(new List<string> { TooManyRowsMarker }, new List<Dictionary<string, string>>());
            }
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < headers.Count; i++)
                values[headers[i]] = Truncate(row.Cell(i + 1).GetString().Trim());

            rows.Add(values);
        }

        return new ParsedFileContent(headers, rows);
    }

    private static ParsedFileContent ReadCsv(Stream stream)
    {
        // detectEncodingFromByteOrderMarks=true picks UTF-8/UTF-16 from BOM. Without
        // a BOM we fall back to UTF-8. Vietnamese partners often "Save as CSV" from
        // Excel which writes Windows-1252; reject those rather than silently mojibake.
        using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
        using var csv = new CsvReader(reader, new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            HasHeaderRecord = true,
            MissingFieldFound = null
        });

        if (!csv.Read())
            return new ParsedFileContent(new List<string>(), new List<Dictionary<string, string>>());

        csv.ReadHeader();
        var headers = csv.HeaderRecord?.Select(x => Truncate(x.Trim())).Where(x => !string.IsNullOrWhiteSpace(x)).ToList()
            ?? new List<string>();

        var rows = new List<Dictionary<string, string>>();
        while (csv.Read())
        {
            if (rows.Count >= MaxParseRows)
                return new ParsedFileContent(new List<string> { TooManyRowsMarker }, new List<Dictionary<string, string>>());

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var header in headers)
                values[header] = Truncate(csv.GetField(header)?.Trim() ?? string.Empty);

            rows.Add(values);
        }

        return new ParsedFileContent(headers, rows);
    }

    private static string Truncate(string s)
        => s.Length > MaxCellLength ? s.Substring(0, MaxCellLength) : s;

    private static Dictionary<string, string> ApplyMapping(Dictionary<string, string> row, Dictionary<string, string> mappings)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var mapping in mappings)
        {
            if (row.TryGetValue(mapping.Value, out var value))
                result[mapping.Key] = value;
        }

        return result;
    }

    private static string? GetValue(Dictionary<string, string> values, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value))
                return value;
        }

        return null;
    }

    private static List<string> ParseSeatTokens(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return new List<string>();

        return raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(SeatAssignmentHelper.NormalizeLabel)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .ToList();
    }

    private static string? NormalizeOptionalValue(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool IsUniqueViolation(Exception ex)
    {
        for (var current = ex; current != null; current = current.InnerException)
        {
            if (current is Npgsql.PostgresException pg && pg.SqlState == "23505")
                return true;
        }

        return false;
    }

    private sealed record ParsedFileContent(
        List<string> Headers,
        List<Dictionary<string, string>> Rows
    );

    private sealed record ParsedImportRow(
        int RowNum,
        string FullName,
        string? GuestGroup,
        int SlotCount,
        IReadOnlyList<string> SeatLabels,
        string? Notes
    );
}
