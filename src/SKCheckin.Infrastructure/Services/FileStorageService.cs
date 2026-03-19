using Microsoft.Extensions.Configuration;
using SKCheckin.Application.Contracts.Services;

namespace SKCheckin.Infrastructure.Services;

public class FileStorageService : IFileStorageService
{
    private readonly string _basePath;
    private static readonly HashSet<string> AllowedFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "templates", "exports", "qrcodes", "imports", "avatars"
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

    public Task<Stream?> GetFileStreamAsync(string filePath)
    {
        var fullPath = GetAbsolutePath(filePath);
        if (!File.Exists(fullPath)) return Task.FromResult<Stream?>(null);
        return Task.FromResult<Stream?>(new FileStream(fullPath, FileMode.Open, FileAccess.Read));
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
