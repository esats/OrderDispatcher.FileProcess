using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using OrderDispatcher.FileProcessor.Options;

namespace OrderDispatcher.FileProcessor.Services;

public class S3FileStorageService : IFileStorageService
{
    private readonly IAmazonS3 _s3Client;
    private readonly AwsStorageOptions _options;

    public S3FileStorageService(IAmazonS3 s3Client, IOptions<AwsStorageOptions> options)
    {
        _s3Client = s3Client;
        _options = options.Value;

        EnsureConfigured();
    }

    public async Task<string> UploadAsync(IFormFile file, CancellationToken cancellationToken = default)
    {
        if (file.Length == 0)
        {
            throw new InvalidOperationException("File is empty.");
        }

        var objectKey = BuildObjectKey(file.FileName);

        using var stream = file.OpenReadStream();
        var request = new PutObjectRequest
        {
            BucketName = _options.BucketName,
            Key = objectKey,
            InputStream = stream,
            ContentType = file.ContentType,
            CannedACL = S3CannedACL.Private
        };

        await _s3Client.PutObjectAsync(request, cancellationToken);
        return BuildPublicPath(objectKey);
    }

    private void EnsureConfigured()
    {
        if (string.IsNullOrWhiteSpace(_options.BucketName))
        {
            throw new InvalidOperationException("AWS bucket name is not configured.");
        }

        if (string.IsNullOrWhiteSpace(_options.Region))
        {
            throw new InvalidOperationException("AWS region is not configured.");
        }
    }

    private string BuildObjectKey(string fileName)
    {
        var extension = Path.GetExtension(fileName);
        var safeExtension = string.IsNullOrWhiteSpace(extension) ? string.Empty : extension;
        var prefix = string.IsNullOrWhiteSpace(_options.Prefix) ? "uploads" : _options.Prefix.Trim('/');

        return $"{prefix}/{Guid.NewGuid():N}{safeExtension}";
    }

    private string BuildPublicPath(string objectKey)
    {
        if (!string.IsNullOrWhiteSpace(_options.BaseUrl))
        {
            return $"{_options.BaseUrl.TrimEnd('/')}/{objectKey}";
        }

        return $"https://{_options.BucketName}.s3.{_options.Region}.amazonaws.com/{objectKey}";
    }
}
