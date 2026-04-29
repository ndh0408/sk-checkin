using Microsoft.EntityFrameworkCore;
using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Admin;
using SKCheckin.Domain.Enums;
using SKCheckin.Infrastructure.Data;

namespace SKCheckin.Infrastructure.Services;

public class AdminStatsService : IAdminStatsService
{
    private readonly AppDbContext _db;

    public AdminStatsService(AppDbContext db) => _db = db;

    public async Task<Result<AdminStatsDto>> GetStatusAsync()
    {
        var dbOk = await _db.Database.CanConnectAsync();

        var uploadPath = Path.GetFullPath("wwwroot/uploads");
        long diskFreeBytes = 0;
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(uploadPath)!);
            diskFreeBytes = drive.AvailableFreeSpace;
        }
        catch { }

        var dto = new AdminStatsDto(
            Database: dbOk ? "Connected" : "Disconnected",
            DiskFreeGb: Math.Round(diskFreeBytes / (1024.0 * 1024 * 1024), 1),
            TotalEvents: await _db.Events.CountAsync(e => !e.IsDeleted),
            ActiveEvents: await _db.Events.CountAsync(e => e.Status == EventStatus.Active && !e.IsDeleted),
            TotalGuests: await _db.Guests.CountAsync(g => !g.IsDeleted),
            TotalCheckins: await _db.Checkins.CountAsync(c => c.IsValid),
            TotalUsers: await _db.Users.CountAsync(u => !u.IsDeleted && u.IsActive),
            ServerTime: DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss UTC"),
            ServerTimeVn: TimeZoneHelper.ToVietnamTime(DateTime.UtcNow).ToString("yyyy-MM-dd HH:mm:ss"),
            Uptime: Environment.TickCount64 / 1000 / 60 + " minutes"
        );

        return Result<AdminStatsDto>.Ok(dto);
    }
}
