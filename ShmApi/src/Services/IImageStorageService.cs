namespace ShmApi.Services;

public interface IImageStorageService
{
    Task<Uri> UploadAsync(
        string blobName,
        Stream content,
        string contentType,
        CancellationToken cancellationToken);
}
