using ClosedXML.Excel;
using CsvHelper;
using CsvHelper.Configuration;
using Microsoft.Extensions.Logging;
using SKCheckin.Application.Common;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Guests;
using SKCheckin.Application.Features.Guests.DTOs;
using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;
using SKCheckin.Domain.Interfaces;
using System.Globalization;

namespace SKCheckin.Infrastructure.Services;

public class GuestService : IGuestService
{
    private readonly IUnitOfWork _uow;
    private readonly IQrCodeService _qrService;
    private readonly ICurrentUserService _currentUser;
    private readonly ILogger<GuestService> _logger;

    public GuestService(IUnitOfWork uow, IQrCodeService qrService, ICurrentUserService currentUser, ILogger<GuestService> logger)
    {
        _uow = uow;
        _qrService = qrService;
        _currentUser = currentUser;
        _logger = logger;
    }

    public async Task<PagedResult<GuestDto>> GetByEventAsync(Guid eventId, int page = 1, int pageSize = 20, string? search = null, string? group = null, string? status = null)
    {
        var (items, total) = await _uow.Guests.GetByEventIdAsync(eventId, page, pageSize, search, group, status);
        var dtos = items.Select(MapToDto).ToList();
        return PagedResult<GuestDto>.Ok(dtos, total, page, pageSize);
    }

    public async Task<Result<GuestDto>> GetByIdAsync(Guid id)
    {
        var g = await _uow.Guests.GetByIdAsync(id);
        if (g == null) return Result<GuestDto>.Fail("Guest not found.");
        return Result<GuestDto>.Ok(MapToDto(g));
    }

    public async Task<Result<GuestDto>> CreateAsync(CreateGuestRequest request)
    {
        var ev = await _uow.Events.GetByIdAsync(request.EventId);
        if (ev == null) return Result<GuestDto>.Fail("Event not found.");

        var guestCode = $"G-{Guid.NewGuid().ToString("N")[..8].ToUpper()}";
        var invitationCode = $"INV-{Guid.NewGuid().ToString("N")[..8].ToUpper()}";
        var guestId = Guid.NewGuid();

        var guest = new Guest
        {
            Id = guestId,
            EventId = request.EventId,
            GuestCode = guestCode,
            FullName = request.FullName,
            DisplayName = request.DisplayName,
            Email = request.Email,
            Phone = request.Phone,
            Company = request.Company,
            Position = request.Position,
            GuestGroup = request.GuestGroup,
            TicketType = request.TicketType,
            SlotCount = request.SlotCount,
            CompanionCount = request.CompanionCount,
            TableNumber = request.TableNumber,
            SeatNumber = request.SeatNumber,
            Zone = request.Zone,
            Notes = request.Notes,
            IsVip = request.IsVip,
            InvitationCode = invitationCode,
            QrToken = _qrService.GenerateQrToken(request.EventId, guestId, invitationCode, ev.QrSecret),
            QrGeneratedAt = DateTime.UtcNow,
            CreatedBy = _currentUser.UserName
        };

        await _uow.Guests.AddAsync(guest);

        ev.TotalGuestCount++;
        ev.TotalSlotCount += guest.SlotCount;
        await _uow.Events.UpdateAsync(ev);
        await _uow.SaveChangesAsync();

        return Result<GuestDto>.Ok(MapToDto(guest));
    }

    public async Task<Result<GuestDto>> UpdateAsync(Guid id, UpdateGuestRequest request)
    {
        var guest = await _uow.Guests.GetByIdAsync(id);
        if (guest == null) return Result<GuestDto>.Fail("Guest not found.");

        guest.FullName = request.FullName;
        guest.DisplayName = request.DisplayName;
        guest.Email = request.Email;
        guest.Phone = request.Phone;
        guest.Company = request.Company;
        guest.Position = request.Position;
        guest.GuestGroup = request.GuestGroup;
        guest.TicketType = request.TicketType;
        guest.SlotCount = request.SlotCount;
        guest.CompanionCount = request.CompanionCount;
        guest.TableNumber = request.TableNumber;
        guest.SeatNumber = request.SeatNumber;
        guest.Zone = request.Zone;
        guest.Notes = request.Notes;
        guest.IsVip = request.IsVip;
        guest.UpdatedBy = _currentUser.UserName;

        await _uow.Guests.UpdateAsync(guest);
        await _uow.SaveChangesAsync();

        return Result<GuestDto>.Ok(MapToDto(guest));
    }

    public async Task<Result> DeleteAsync(Guid id)
    {
        var guest = await _uow.Guests.GetByIdAsync(id);
        if (guest == null) return Result.Fail("Guest not found.");

        var ev = await _uow.Events.GetByIdAsync(guest.EventId);
        if (ev != null)
        {
            ev.TotalGuestCount = Math.Max(0, ev.TotalGuestCount - 1);
            ev.TotalSlotCount = Math.Max(0, ev.TotalSlotCount - guest.SlotCount);
            await _uow.Events.UpdateAsync(ev);
        }

        await _uow.Guests.SoftDeleteAsync(id);
        await _uow.SaveChangesAsync();
        return Result.Ok("Guest deleted.");
    }

    public async Task<Result<GuestImportResult>> ImportFromFileAsync(Guid eventId, Stream fileStream, string fileName, Dictionary<string, string>? columnMappings = null)
    {
        var ev = await _uow.Events.GetByIdAsync(eventId);
        if (ev == null) return Result<GuestImportResult>.Fail("Event not found.");

        var errors = new List<ImportError>();
        var guests = new List<Guest>();
        var ext = Path.GetExtension(fileName).ToLower();

        try
        {
            List<Dictionary<string, string>> rows;

            if (ext == ".xlsx" || ext == ".xls")
                rows = ReadExcel(fileStream);
            else if (ext == ".csv")
                rows = ReadCsv(fileStream);
            else
                return Result<GuestImportResult>.Fail("Unsupported file format. Use .xlsx or .csv");

            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                var mapped = columnMappings != null ? ApplyMapping(row, columnMappings) : row;

                var fullName = GetValue(mapped, "FullName", "Name", "Họ tên", "HoTen");
                if (string.IsNullOrWhiteSpace(fullName))
                {
                    errors.Add(new ImportError(i + 2, "FullName", "Full name is required."));
                    continue;
                }

                var invCode = $"INV-{Guid.NewGuid().ToString("N")[..8].ToUpper()}";
                var guestId = Guid.NewGuid();
                var qrToken = _qrService.GenerateQrToken(eventId, guestId, invCode, ev.QrSecret);

                guests.Add(new Guest
                {
                    Id = guestId,
                    EventId = eventId,
                    GuestCode = $"G-{Guid.NewGuid().ToString("N")[..8].ToUpper()}",
                    FullName = fullName,
                    DisplayName = GetValue(mapped, "DisplayName", "Tên hiển thị"),
                    Email = GetValue(mapped, "Email"),
                    Phone = GetValue(mapped, "Phone", "Điện thoại", "SĐT"),
                    Company = GetValue(mapped, "Company", "Công ty"),
                    Position = GetValue(mapped, "Position", "Chức vụ"),
                    GuestGroup = GetValue(mapped, "GuestGroup", "Group", "Nhóm"),
                    TicketType = GetValue(mapped, "TicketType", "Loại vé"),
                    SlotCount = int.TryParse(GetValue(mapped, "SlotCount", "Slot", "Số slot"), out var sc) ? sc : 1,
                    CompanionCount = int.TryParse(GetValue(mapped, "CompanionCount", "Companion"), out var cc) ? cc : 0,
                    TableNumber = GetValue(mapped, "TableNumber", "Table", "Bàn"),
                    SeatNumber = GetValue(mapped, "SeatNumber", "Seat", "Ghế"),
                    Zone = GetValue(mapped, "Zone", "Khu vực"),
                    Notes = GetValue(mapped, "Notes", "Ghi chú"),
                    IsVip = GetValue(mapped, "IsVip", "VIP")?.ToLower() is "true" or "1" or "yes" or "có",
                    InvitationCode = invCode,
                    QrToken = qrToken,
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
                    ev.TotalGuestCount += guests.Count;
                    ev.TotalSlotCount += guests.Sum(g => g.SlotCount);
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

            _logger.LogInformation("Imported {Count} guests to event {EventId} by {User}", guests.Count, eventId, _currentUser.UserName);
            return Result<GuestImportResult>.Ok(new GuestImportResult(
                guests.Count + errors.Count, guests.Count, errors.Count, errors
            ));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error importing guests to event {EventId}", eventId);
            return Result<GuestImportResult>.Fail($"Import error: {ex.Message}");
        }
    }

    public async Task<Result<int>> GenerateQrCodesAsync(Guid eventId, List<Guid>? guestIds = null)
    {
        var ev = await _uow.Events.GetByIdAsync(eventId);
        if (ev == null) return Result<int>.Fail("Event not found.");

        var query = _uow.Guests.Query().Where(g => g.EventId == eventId);
        if (guestIds != null && guestIds.Any())
            query = query.Where(g => guestIds.Contains(g.Id));

        var guests = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(query);
        foreach (var guest in guests)
        {
            guest.QrToken = _qrService.GenerateQrToken(eventId, guest.Id, guest.InvitationCode, ev.QrSecret);
            guest.QrGeneratedAt = DateTime.UtcNow;
            await _uow.Guests.UpdateAsync(guest);
        }

        await _uow.SaveChangesAsync();
        return Result<int>.Ok(guests.Count, $"Generated QR codes for {guests.Count} guests.");
    }

    private List<Dictionary<string, string>> ReadExcel(Stream stream)
    {
        var rows = new List<Dictionary<string, string>>();
        using var workbook = new XLWorkbook(stream);
        var ws = workbook.Worksheets.First();
        var headerRow = ws.FirstRowUsed();
        if (headerRow == null) return rows;

        var headers = headerRow.CellsUsed().Select(c => c.GetString().Trim()).ToList();
        foreach (var row in ws.RowsUsed().Skip(1))
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < headers.Count; i++)
                dict[headers[i]] = row.Cell(i + 1).GetString().Trim();
            rows.Add(dict);
        }
        return rows;
    }

    private List<Dictionary<string, string>> ReadCsv(Stream stream)
    {
        var rows = new List<Dictionary<string, string>>();
        using var reader = new StreamReader(stream);
        using var csv = new CsvReader(reader, new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            HasHeaderRecord = true,
            MissingFieldFound = null
        });

        csv.Read();
        csv.ReadHeader();
        while (csv.Read())
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var header in csv.HeaderRecord!)
                dict[header.Trim()] = csv.GetField(header)?.Trim() ?? "";
            rows.Add(dict);
        }
        return rows;
    }

    private static Dictionary<string, string> ApplyMapping(Dictionary<string, string> row, Dictionary<string, string> mappings)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (systemField, excelColumn) in mappings)
        {
            if (row.TryGetValue(excelColumn, out var value))
                result[systemField] = value;
        }
        return result;
    }

    private static string? GetValue(Dictionary<string, string> dict, params string[] keys)
    {
        foreach (var key in keys)
            if (dict.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val))
                return val;
        return null;
    }

    private static GuestDto MapToDto(Guest g) => new(
        g.Id, g.EventId, g.GuestCode, g.FullName, g.DisplayName,
        g.Email, g.Phone, g.Company, g.Position,
        g.GuestGroup, g.TicketType,
        g.SlotCount, g.CompanionCount,
        g.TableNumber, g.SeatNumber, g.Zone,
        g.InvitationCode,
        g.CheckinStatus, g.CheckinTime,
        g.CheckinGate, g.CheckinBy,
        g.Notes, g.IsVip, !string.IsNullOrEmpty(g.QrToken), g.CreatedAt
    );
}
