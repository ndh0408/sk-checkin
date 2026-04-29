namespace SKCheckin.Application.Contracts.Services;

public interface IFileStorageService
{
    Task<string> SaveFileAsync(Stream stream, string fileName, string folder);
    Task DeleteFileAsync(string filePath);
    Task<Stream?> GetFileStreamAsync(string filePath);
    string GetAbsolutePath(string relativePath);
}
