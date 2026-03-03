namespace OrderDispatcher.FileProcessor.Models
{
    public sealed record ImagesByIdsRequest(IReadOnlyList<int> masterIds);
    public sealed record ImageUrlsByItemIdResponse(int MasterId, IReadOnlyList<string> ImageUrls);
    public sealed record ImageMasterImages(int ImageMasterId, IReadOnlyList<string> ImageUrls);

}
