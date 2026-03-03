using OrderDispatcher.FileProcessor.Models;

namespace OrderDispatcher.FileProcessor.Services;

public interface IFileRecordRepository
{
    Task<int> CreateMasterWithDetailsAsync(string? createdBy, IReadOnlyList<string> fileUrls, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> GetImageUrlsByMasterIdAsync(int imageMasterId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ImageMasterImages>> GetImageUrlsByMasterIdsAsync(IReadOnlyCollection<int> imageMasterIds, CancellationToken cancellationToken = default);
}

