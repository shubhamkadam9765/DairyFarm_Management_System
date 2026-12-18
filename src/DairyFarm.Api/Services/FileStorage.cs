using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace DairyFarm.Api.Services;

public class FileStorageOptions
{
    public string RootPath { get; set; } = "App_Data/Statements";
    public int MaxFileSizeMb { get; set; } = 15;
}

public record StoredFile(string OriginalFileName, string RelativePath,
    string ContentType, long FileSize, string Sha256);

public interface IStatementFileStore
{
    Task<StoredFile> SaveAsync(IFormFile file, CancellationToken cancellationToken);
}

public class LocalStatementFileStore(
    IWebHostEnvironment environment,
    IOptions<FileStorageOptions> options) : IStatementFileStore
{
    public async Task<StoredFile> SaveAsync(IFormFile file, CancellationToken cancellationToken)
    {
        if (file.Length <= 0) throw new InvalidOperationException("The uploaded file is empty.");
        if (file.Length > options.Value.MaxFileSizeMb * 1024L * 1024L)
            throw new InvalidOperationException("File exceeds the configured upload size limit.");

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension is not ".jpg" and not ".jpeg" and not ".png" and not ".webp" and not ".pdf")
            throw new InvalidOperationException("Only JPG, PNG, WEBP and PDF files are allowed.");

        var safeName = $"{Guid.NewGuid():N}{extension}";
        var root = Path.Combine(environment.ContentRootPath, options.Value.RootPath);
        Directory.CreateDirectory(root);
        var fullPath = Path.Combine(root, safeName);

        await using (var stream = new FileStream(fullPath, FileMode.CreateNew))
            await file.CopyToAsync(stream, cancellationToken);

        await using var read = File.OpenRead(fullPath);
        var hash = Convert.ToHexString(await SHA256.HashDataAsync(read, cancellationToken));

        return new StoredFile(
            Path.GetFileName(file.FileName),
            Path.Combine(options.Value.RootPath, safeName).Replace('\\', '/'),
            file.ContentType,
            file.Length,
            hash);
    }
}
