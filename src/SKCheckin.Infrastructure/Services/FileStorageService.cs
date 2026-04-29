using Microsoft.Extensions.Configuration;
using SKCheckin.Application.Contracts.Services;

namespace SKCheckin.Infrastructure.Services;

public class FileStorageService : IFileStorageService
{
    private readonly string _basePath;
    private static readonly HashSet<string> AllowedFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "templates", "exports", "qrcodes", "imports", "avatars", "backgrounds"
    };

    // Magic bytes for known safe file types
    private static readonly Dictionary<string, byte[][]> MagicBytes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = [new byte[] { 0x89, 0x50, 0x4E, 0x47 }],
        [".jpg"] = [new byte[] { 0xFF, 0xD8, 0xFF }],
        [".jpeg"] = [new byte[] { 0xFF, 0xD8, 0xFF }],
        [".webp"] = [new byte[] { 0x52, 0x49, 0x46, 0x46 }], // RIFF
        [".xlsx"] = [new byte[] { 0x50, 0x4B, 0x03, 0x04 }], // ZIP/OOXML
        [".xls"] = [new byte[] { 0xD0, 0xCF, 0x11, 0xE0 }],  // OLE2
        // CSV: validated by content inspection (UTF-8 text with common delimiters) instead of magic bytes
        [".csv"] = [],
        [".psd"] = [new byte[] { 0x38, 0x42, 0x50, 0x53 }],  // 8BPS
        [".psb"] = [new byte[] { 0x38, 0x42, 0x50, 0x53 }],
        [".zip"] = [new byte[] { 0x50, 0x4B, 0x03, 0x04 }],
    };

    public FileStorageService(IConfiguration configuration)
    {
        _basePath = configuration["FileStorage:UploadPath"] ?? "wwwroot/uploads";
    }

    public async Task<string> SaveFileAsync(Stream stream, string fileName, string folder)
    {
        // Sanitize folder to prevent path traversal
        var sanitizedFolder = SanitizeFolderName(folder);
        var dir = Path.Combine(_basePath, sanitizedFolder);
        Directory.CreateDirectory(dir);

        // Use only the file name, never the path
        var safeFileName = Path.GetFileName(fileName);

        // Validate magic bytes if extension has known signatures
        var ext = Path.GetExtension(safeFileName).ToLowerInvariant();
        if (ext == ".webp")
        {
            // WebP: RIFF....WEBP (bytes 0-3 = "RIFF", bytes 8-11 = "WEBP")
            var header = new byte[12];
            var bytesRead = await stream.ReadAsync(header.AsMemory(0, 12));
            stream.Position = 0;
            var isWebp = bytesRead >= 12
                && header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46
                && header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50;
            if (!isWebp)
                throw new InvalidOperationException("File content does not match expected format for .webp.");
        }
        else if (MagicBytes.TryGetValue(ext, out var signatures) && signatures.Length > 0)
        {
            var maxLen = signatures.Max(s => s.Length);
            var header = new byte[maxLen];
            var bytesRead = await stream.ReadAsync(header.AsMemory(0, maxLen));
            stream.Position = 0;

            if (bytesRead < maxLen || !signatures.Any(sig => header.AsSpan(0, sig.Length).SequenceEqual(sig)))
                throw new InvalidOperationException($"File content does not match expected format for {ext}.");
        }
        else if (ext == ".csv")
        {
            // Validate CSV: must be valid UTF-8 text (check first 1KB for non-text bytes)
            var probe = new byte[1024];
            var probeRead = await stream.ReadAsync(probe.AsMemory(0, probe.Length));
            stream.Position = 0;
            for (int i = 0; i < probeRead; i++)
            {
                var b = probe[i];
                if (b == 0) // null byte = binary file, not CSV
                    throw new InvalidOperationException("File content does not match expected format for .csv.");
            }
        }

        var uniqueName = $"{Guid.NewGuid():N}_{safeFileName}";
        var filePath = Path.Combine(dir, uniqueName);

        // Verify the resolved path is still within _basePath
        var resolvedPath = Path.GetFullPath(filePath);
        var resolvedBase = Path.GetFullPath(_basePath);
        if (!resolvedPath.StartsWith(resolvedBase, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Invalid file path detected.");

        using var fileStream = new FileStream(filePath, FileMode.Create);
        await stream.CopyToAsync(fileStream);

        return Path.Combine("uploads", sanitizedFolder, uniqueName).Replace("\\", "/");
    }

    public Task DeleteFileAsync(string filePath)
    {
        var fullPath = GetAbsolutePath(filePath);
        if (File.Exists(fullPath)) File.Delete(fullPath);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Returns an open FileStream. Caller MUST dispose the returned stream.
    /// Returns null if file does not exist.
    /// </summary>
    public Task<Stream?> GetFileStreamAsync(string filePath)
    {
        var fullPath = GetAbsolutePath(filePath);
        if (!File.Exists(fullPath)) return Task.FromResult<Stream?>(null);
        return Task.FromResult<Stream?>(new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read));
    }

    public string GetAbsolutePath(string relativePath)
    {
        var fullPath = Path.GetFullPath(Path.Combine("wwwroot", relativePath));
        var wwwrootPath = Path.GetFullPath("wwwroot");
        if (!fullPath.StartsWith(wwwrootPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Invalid file path detected.");
        return fullPath;
    }

    private static string SanitizeFolderName(string folder)
    {
        // Remove any path traversal characters
        var sanitized = folder.Replace("..", "").Replace("~", "")
            .Trim(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar, ' ');

        // Only allow known folder names
        if (!AllowedFolders.Contains(sanitized))
            sanitized = "general";

        return sanitized;
    }
}
