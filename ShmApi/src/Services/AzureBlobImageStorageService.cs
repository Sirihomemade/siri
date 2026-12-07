using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace ShmApi.Services;

public sealed class AzureBlobImageStorageService(
    BlobServiceClient blobServiceClient,
    IConfiguration configuration) : IImageStorageService
{
    public async Task<Uri> UploadAsync(
        string blobName,
        Stream content,
        string contentType,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(blobName))
        {
            throw new ArgumentException("A blob name is required.", nameof(blobName));
        }

        var containerName = configuration["Storage:ContainerName"] ?? "product-images";
        var container = blobServiceClient.GetBlobContainerClient(containerName);
        await container.CreateIfNotExistsAsync(cancellationToken: cancellationToken);

        var blob = container.GetBlobClient(blobName);
        await blob.UploadAsync(
            content,
            new BlobUploadOptions
            {
                HttpHeaders = new BlobHttpHeaders { ContentType = contentType }
            },
            cancellationToken);

        return blob.Uri;
    }
}
