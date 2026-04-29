namespace SKCheckin.Application.Common;

public static class FileValidation
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".webp" };

    private static readonly HashSet<string> ImportExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".xlsx", ".xls", ".csv" };

    private static readonly HashSet<string> TemplateExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".psd", ".psb", ".png", ".jpg", ".jpeg" };

    public const long MaxImageSize = 5 * 1024 * 1024;       // 5MB
    public const long MaxImportSize = 10 * 1024 * 1024;      // 10MB
    public const long MaxTemplateSize = 100 * 1024 * 1024;   // 100MB

    public static bool IsValidImageExtension(string fileName)
        => ImageExtensions.Contains(Path.GetExtension(fileName).ToLowerInvariant());

    public static bool IsValidImportExtension(string fileName)
        => ImportExtensions.Contains(Path.GetExtension(fileName).ToLowerInvariant());

    public static bool IsValidTemplateExtension(string fileName)
        => TemplateExtensions.Contains(Path.GetExtension(fileName).ToLowerInvariant());
}
