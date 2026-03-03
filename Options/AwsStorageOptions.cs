namespace OrderDispatcher.FileProcessor.Options;

public class AwsStorageOptions
{
    public const string SectionName = "Aws";

    public string Region { get; set; } = string.Empty;

    public string BucketName { get; set; } = string.Empty;

    public string? BaseUrl { get; set; }

    public string? Prefix { get; set; }

    public string? AccessKeyId { get; set; }

    public string? SecretAccessKey { get; set; }

    public string? SessionToken { get; set; }
}
