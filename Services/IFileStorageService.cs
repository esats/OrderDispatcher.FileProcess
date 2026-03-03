using Microsoft.AspNetCore.Http;

namespace OrderDispatcher.FileProcessor.Services;

public interface IFileStorageService
{
    Task<string> UploadAsync(IFormFile file, CancellationToken cancellationToken = default);
}
