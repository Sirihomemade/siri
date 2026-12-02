import { randomUUID } from "node:crypto";

const imageTypes = new Map([
  ["image/jpeg", "jpg"],
  ["image/png", "png"],
  ["image/webp", "webp"],
  ["image/gif", "gif"],
]);

export async function storeProductImage(bucket, productId, image) {
  const value = String(image || "").trim();
  if (!value.startsWith("data:")) return value;
  const match = value.match(/^data:(image\/[a-zA-Z0-9.+-]+);base64,([A-Za-z0-9+/]+={0,2})$/);
  const extension = match && imageTypes.get(match[1].toLowerCase());
  if (!match || !extension) {
    const error = new Error("Uploaded product images must be JPEG, PNG, WebP, or GIF.");
    error.status = 400;
    error.expose = true;
    throw error;
  }
  const content = Buffer.from(match[2], "base64");
  if (content.length > 5 * 1024 * 1024) {
    const error = new Error("Product images must be smaller than 5 MB.");
    error.status = 413;
    error.expose = true;
    throw error;
  }
  if (!bucket) {
    const error = new Error("Configure Firebase Storage before uploading product images.");
    error.status = 503;
    error.expose = true;
    throw error;
  }
  const objectName = `product-images/${encodeURIComponent(productId)}/${randomUUID()}.${extension}`;
  const token = randomUUID();
  await bucket.file(objectName).save(content, {
    resumable: false,
    metadata: {
      contentType: match[1],
      cacheControl: "public, max-age=31536000",
      metadata: { firebaseStorageDownloadTokens: token },
    },
  });
  return `https://firebasestorage.googleapis.com/v0/b/${bucket.name}/o/${encodeURIComponent(objectName)}?alt=media&token=${token}`;
}

export async function migrateInlineImagesToStorage(bucket, source) {
  const uploadedImages = new Map();
  async function migrateImage(image, storageId) {
    if (!String(image || "").startsWith("data:")) return image;
    if (!uploadedImages.has(image)) {
      uploadedImages.set(image, await storeProductImage(bucket, storageId, image));
    }
    return uploadedImages.get(image);
  }
  for (const product of source.products) {
    product.image = await migrateImage(product.image, product.id);
  }
  for (const order of source.orders) {
    for (const item of order.items || []) {
      item.image = await migrateImage(item.image, `${order.id}-${item.productId}`);
    }
  }
}
