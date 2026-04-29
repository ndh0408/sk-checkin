using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SKCheckin.Domain.Interfaces;
using SKCheckin.Infrastructure.Data;

namespace SKCheckin.Infrastructure.Services;

/// <summary>
/// Periodically trims audit rows and unreferenced upload files.
/// </summary>
public class AuditCleanupService : BackgroundService
{
    private static readonly TimeSpan RetentionWindow = TimeSpan.FromDays(180);
    private static readonly TimeSpan TickInterval = TimeSpan.FromHours(6);
    private static readonly TimeSpan UploadRetentionWindow = TimeSpan.FromDays(90);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<AuditCleanupService> _logger;

    public AuditCleanupService(IServiceScopeFactory scopeFactory, ILogger<AuditCleanupService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("AuditCleanupService started (retention: {Days} days)", RetentionWindow.TotalDays);

        try
        {
            await Task.Delay(TimeSpan.FromMinutes(10), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CleanupOnceAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "AuditCleanupService tick failed");
            }

            try
            {
                await Task.Delay(TickInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task CleanupOnceAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IAuditLogRepository>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var cutoff = DateTime.UtcNow - RetentionWindow;
        var deleted = await repo.DeleteOlderThanAsync(cutoff, cancellationToken);

        if (deleted > 0)
        {
            _logger.LogInformation(
                "AuditCleanup: deleted {Count} audit rows older than {Cutoff:yyyy-MM-dd}",
                deleted,
                cutoff);
        }

        await CleanupUploadFilesAsync(db, cancellationToken);
    }

    private async Task CleanupUploadFilesAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var contentRoot = Directory.GetCurrentDirectory();
        var wwwrootRoot = Path.Combine(contentRoot, "wwwroot");
        var uploadsRoot = Path.Combine(wwwrootRoot, "uploads");
        if (!Directory.Exists(uploadsRoot))
            return;

        var protectedPaths = await BuildReferencedUploadPathSetAsync(db, cancellationToken);
        var cutoff = DateTime.UtcNow - UploadRetentionWindow;
        var deletedCount = 0;

        foreach (var file in Directory.EnumerateFiles(uploadsRoot, "*", SearchOption.AllDirectories))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(file) >= cutoff)
                    continue;

                var relativePath = Path.GetRelativePath(wwwrootRoot, file).Replace("\\", "/");
                if (protectedPaths.Contains(relativePath))
                    continue;

                File.Delete(file);
                deletedCount++;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to delete upload file {File}", file);
            }
        }

        foreach (var directory in Directory.EnumerateDirectories(uploadsRoot, "*", SearchOption.AllDirectories)
                     .OrderByDescending(x => x.Length))
        {
            try
            {
                if (!Directory.EnumerateFileSystemEntries(directory).Any())
                    Directory.Delete(directory);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to delete empty upload folder {Directory}", directory);
            }
        }

        if (deletedCount > 0)
        {
            _logger.LogInformation(
                "UploadCleanup: deleted {Count} unreferenced files older than {Days} days",
                deletedCount,
                UploadRetentionWindow.TotalDays);
        }
    }

    private static async Task<HashSet<string>> BuildReferencedUploadPathSetAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var referencedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var eventImages = await db.Events
            .AsNoTracking()
            .Select(x => x.BackgroundImageUrl)
            .Where(x => x != null)
            .ToListAsync(cancellationToken);

        var guestAvatars = await db.Guests
            .AsNoTracking()
            .Select(x => x.AvatarUrl)
            .Where(x => x != null)
            .ToListAsync(cancellationToken);

        foreach (var path in eventImages.Concat(guestAvatars))
        {
            var normalized = NormalizeStoredUploadPath(path);
            if (!string.IsNullOrWhiteSpace(normalized))
                referencedPaths.Add(normalized);
        }

        return referencedPaths;
    }

    private static string? NormalizeStoredUploadPath(string? rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
            return null;

        var cleaned = rawPath.Trim().Replace("\\", "/");
        var queryIndex = cleaned.IndexOf('?', StringComparison.Ordinal);
        if (queryIndex >= 0)
            cleaned = cleaned[..queryIndex];

        cleaned = cleaned.TrimStart('/');
        if (!cleaned.StartsWith("uploads/", StringComparison.OrdinalIgnoreCase))
            return null;

        return cleaned;
    }
}
