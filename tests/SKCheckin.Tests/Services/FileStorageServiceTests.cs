using Microsoft.Extensions.Configuration;
using SKCheckin.Infrastructure.Services;

namespace SKCheckin.Tests.Services;

public class FileStorageServiceTests
{
    private readonly FileStorageService _sut;
    private readonly string _tempDir;

    public FileStorageServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "sk_test_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_tempDir);

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["FileStorage:UploadPath"] = _tempDir
            })
            .Build();

        _sut = new FileStorageService(config);
    }

    [Fact]
    public async Task SaveFileAsync_ValidPng_SavesFile()
    {
        // PNG magic bytes + minimal content
        var content = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00 };
        using var stream = new MemoryStream(content);

        var path = await _sut.SaveFileAsync(stream, "test.png", "templates");

        Assert.StartsWith("uploads/templates/", path);
        Assert.EndsWith(".png", path);
    }

    [Fact]
    public async Task SaveFileAsync_InvalidMagicBytes_Throws()
    {
        var content = new byte[] { 0x00, 0x00, 0x00, 0x00 };
        using var stream = new MemoryStream(content);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.SaveFileAsync(stream, "fake.png", "templates"));
    }

    [Fact]
    public async Task SaveFileAsync_DisallowedFolder_UsesGeneral()
    {
        var content = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00 };
        using var stream = new MemoryStream(content);

        var path = await _sut.SaveFileAsync(stream, "test.png", "../../etc");

        Assert.StartsWith("uploads/general/", path);
    }

    [Fact]
    public async Task SaveFileAsync_PathTraversal_UsesGeneral()
    {
        var content = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00 };
        using var stream = new MemoryStream(content);

        // "..~secretfolder" -> sanitized to "secretfolder" which is not in allowed list -> "general"
        var path = await _sut.SaveFileAsync(stream, "test.png", "..~secretfolder");

        Assert.StartsWith("uploads/general/", path);
    }

    [Fact]
    public async Task SaveFileAsync_CsvWithNullByte_Throws()
    {
        // CSV with null byte should fail validation
        var content = new byte[] { 0x48, 0x65, 0x6C, 0x6C, 0x6F, 0x00, 0x57, 0x6F, 0x72, 0x6C, 0x64 }; // "Hello\0World"
        using var stream = new MemoryStream(content);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.SaveFileAsync(stream, "data.csv", "imports"));
    }

    [Fact]
    public async Task SaveFileAsync_ValidCsv_Saves()
    {
        var content = System.Text.Encoding.UTF8.GetBytes("Name,Email\nJohn,john@test.com\n");
        using var stream = new MemoryStream(content);

        var path = await _sut.SaveFileAsync(stream, "data.csv", "imports");

        Assert.StartsWith("uploads/imports/", path);
    }
}
