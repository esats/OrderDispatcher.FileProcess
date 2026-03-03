using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using OrderDispatcher.FileProcessor.Models;

namespace OrderDispatcher.FileProcessor.Services;

public class FileRecordRepository : IFileRecordRepository
{
    private readonly string _connectionString;

    public FileRecordRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection connection string is missing.");
    }

    public async Task<int> CreateMasterWithDetailsAsync(string? createdBy, IReadOnlyList<string> fileUrls, CancellationToken cancellationToken = default)
    {
        if (fileUrls is null || fileUrls.Count == 0)
        {
            throw new ArgumentException("At least one file URL is required.", nameof(fileUrls));
        }

        var now = DateTime.UtcNow;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        var masterId = await connection.ExecuteScalarAsync<int>(
            new CommandDefinition(
                @"INSERT INTO dbo.FileMasters (CreatedBy, CreatedDate, IsActive)
                  OUTPUT INSERTED.Id
                  VALUES (@CreatedBy, @CreatedDate, @IsActive);",
                new
                {
                    CreatedBy = createdBy,
                    CreatedDate = now,
                    IsActive = true
                },
                transaction: transaction,
                cancellationToken: cancellationToken));

        var detailSql = @"INSERT INTO dbo.FileDetails (CreatedBy, CreatedDate, IsActive, FileMasterId, FileUrl)
                          VALUES (@CreatedBy, @CreatedDate, @IsActive, @FileMasterId, @FileUrl);";

        var detailRows = fileUrls.Select(fileUrl => new
        {
            CreatedBy = createdBy,
            CreatedDate = now,
            IsActive = true,
            FileMasterId = masterId,
            FileUrl = fileUrl
        });

        await connection.ExecuteAsync(new CommandDefinition(detailSql, detailRows, transaction: transaction, cancellationToken: cancellationToken));

        await transaction.CommitAsync(cancellationToken);

        return masterId;
    }

    public async Task<IReadOnlyList<string>> GetImageUrlsByMasterIdAsync(int imageMasterId, CancellationToken cancellationToken = default)
    {
        if (imageMasterId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(imageMasterId), "ImageMasterId must be greater than zero.");
        }

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        const string sql = @"
                        SELECT fd.FileUrl
                        FROM dbo.FileMasters fm
                        INNER JOIN dbo.FileDetails fd ON fd.FileMasterId = fm.Id
                        WHERE fm.Id = @ImageMasterId
                        AND fm.IsActive = 1
                        AND fd.IsActive = 1
                        ORDER BY fd.Id;";

        var results = await connection.QueryAsync<string>(
            new CommandDefinition(sql, new { ImageMasterId = imageMasterId }, cancellationToken: cancellationToken));

        return results.AsList();
    }

    public async Task<IReadOnlyList<ImageMasterImages>> GetImageUrlsByMasterIdsAsync(IReadOnlyCollection<int> imageMasterIds, CancellationToken cancellationToken = default)
    {
        if (imageMasterIds is null || imageMasterIds.Count == 0)
        {
            throw new ArgumentException("At least one ImageMasterId is required.", nameof(imageMasterIds));
        }

        if (imageMasterIds.Any(id => id <= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(imageMasterIds), "All ImageMasterIds must be greater than zero.");
        }

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        const string sql = @"
                        SELECT fd.FileMasterId, fd.FileUrl
                        FROM dbo.FileMasters fm
                        INNER JOIN dbo.FileDetails fd ON fd.FileMasterId = fm.Id
                        WHERE fm.Id IN @ImageMasterIds
                        AND fm.IsActive = 1
                        AND fd.IsActive = 1
                        ORDER BY fd.FileMasterId, fd.Id;";

        var results = await connection.QueryAsync(
            new CommandDefinition(sql, new { ImageMasterIds = imageMasterIds }, cancellationToken: cancellationToken));

        var grouped = results
            .GroupBy(row => (int)row.FileMasterId)
            .Select(group => new ImageMasterImages(group.Key, group.Select(row => (string)row.FileUrl).ToList()))
            .ToList();

        return grouped;
    }
}
