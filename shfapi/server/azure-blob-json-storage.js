import { DefaultAzureCredential } from "@azure/identity";
import { BlobServiceClient } from "@azure/storage-blob";

export function createAzureBlobJsonStorage(environment = process.env) {
  const connectionString = String(environment.AZURE_STORAGE_CONNECTION_STRING || "").trim();
  const accountUrl = String(environment.AZURE_STORAGE_ACCOUNT_URL || "").trim();
  const containerName = String(environment.AZURE_STORAGE_CONTAINER || "siri-backups").trim();
  const blobName = String(environment.AZURE_STORAGE_BLOB_NAME || "app-state.json").trim();
  if (!connectionString && !accountUrl) return null;

  const service = connectionString
    ? BlobServiceClient.fromConnectionString(connectionString)
    : new BlobServiceClient(accountUrl, new DefaultAzureCredential());
  const container = service.getContainerClient(containerName);
  const blob = container.getBlockBlobClient(blobName);

  async function initialize() {
    await container.createIfNotExists();
  }

  async function load() {
    try {
      const properties = await blob.getProperties();
      const downloaded = await blob.downloadToBuffer();
      const snapshot = JSON.parse(downloaded.toString("utf8"));
      if (snapshot && snapshot.data && snapshot.updatedAt) return snapshot;
      return { data: snapshot, updatedAt: properties.lastModified?.toISOString() || new Date(0).toISOString() };
    } catch (error) {
      if (error.statusCode === 404) return null;
      throw error;
    }
  }

  async function save(data, updatedAt = new Date().toISOString()) {
    const content = JSON.stringify({ version: 1, updatedAt, data });
    await blob.upload(content, Buffer.byteLength(content), {
      blobHTTPHeaders: { blobContentType: "application/json; charset=utf-8" },
    });
    return { data, updatedAt };
  }

  async function ping() {
    await container.getProperties();
  }

  return { initialize, load, save, ping };
}
