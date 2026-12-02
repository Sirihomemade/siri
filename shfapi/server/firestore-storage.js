import { createHash } from "node:crypto";

const collectionNames = {
  products: "products",
  customers: "customers",
  adminUsers: "adminUsers",
  orders: "orders",
  payments: "payments",
  supportTickets: "supportTickets",
  productSearches: "productSearches",
};

function documentId(collection, record) {
  const id = collection === "payments"
    ? record.gatewayOrderId
    : collection === "productSearches"
      ? createHash("sha256")
        .update(`${record.productId}:${record.searchDate}:${record.visitorHash}`)
        .digest("hex")
      : record.id;
  if (!id || String(id).includes("/")) {
    throw new Error(`A valid document ID is required for ${collection}.`);
  }
  return String(id);
}

function withoutSecrets(record) {
  const { passwordHash, ...safeRecord } = record;
  return JSON.parse(JSON.stringify(safeRecord));
}

export function createFirestoreStorage(firestore) {
  async function load() {
    const entries = await Promise.all(Object.entries(collectionNames).map(async ([key, collection]) => {
      const snapshot = await firestore.collection(collection).get();
      const records = snapshot.docs.map((document) => {
        const { sortOrder, ...record } = document.data();
        return { ...record, _sortOrder: sortOrder };
      });
      records.sort((left, right) => (left._sortOrder ?? 0) - (right._sortOrder ?? 0));
      return [key, records.map(({ _sortOrder, ...record }) => record)];
    }));
    const settings = await firestore.collection("appSettings").doc("catalog").get();
    return { ...Object.fromEntries(entries), catalogVersion: settings.data()?.catalogVersion || "" };
  }

  async function save(data) {
    const writer = firestore.bulkWriter();
    for (const [key, collection] of Object.entries(collectionNames)) {
      const records = data[key] || [];
      const existing = await firestore.collection(collection).get();
      const activeIds = new Set();
      records.forEach((record, sortOrder) => {
        const id = documentId(key, record);
        activeIds.add(id);
        const value = { ...withoutSecrets(record), sortOrder };
        writer.set(firestore.collection(collection).doc(id), value);
      });
      for (const document of existing.docs) {
        if (!activeIds.has(document.id)) writer.delete(document.ref);
      }
    }
    writer.set(firestore.collection("appSettings").doc("catalog"), {
      catalogVersion: data.catalogVersion || "",
    });
    await writer.close();
  }

  async function isEmpty() {
    for (const collection of [...Object.values(collectionNames), "appSettings"]) {
      const snapshot = await firestore.collection(collection).limit(1).get();
      if (!snapshot.empty) return false;
    }
    return true;
  }

  async function recordProductSearches(products, searchDate, visitorHash, searchTerm, searchedAt) {
    for (const product of products) {
      const key = createHash("sha256")
        .update(`${product.id}:${searchDate}:${visitorHash}`)
        .digest("hex");
      const reference = firestore.collection(collectionNames.productSearches).doc(key);
      await firestore.runTransaction(async (transaction) => {
        const snapshot = await transaction.get(reference);
        const current = snapshot.exists ? snapshot.data() : {};
        transaction.set(reference, {
          productId: product.id,
          productName: product.name,
          searchDate,
          visitorHash,
          searchTerm,
          searchCount: Number(current.searchCount || 0) + 1,
          lastSearchedAt: searchedAt,
        });
      });
    }
  }

  async function getProductSearchAnalytics(periodDays = 30) {
    const firstDay = new Date(Date.now() - (Math.max(1, periodDays) - 1) * 24 * 60 * 60 * 1000)
      .toISOString().slice(0, 10);
    const snapshot = await firestore.collection(collectionNames.productSearches)
      .where("searchDate", ">=", firstDay)
      .get();
    const products = new Map();
    const visitors = new Set();
    let totalSearches = 0;
    for (const document of snapshot.docs) {
      const row = document.data();
      const product = products.get(row.productId) || {
        productId: row.productId,
        productName: row.productName,
        searches: 0,
        visitors: new Set(),
      };
      product.searches += Number(row.searchCount || 0);
      product.visitors.add(row.visitorHash);
      visitors.add(row.visitorHash);
      products.set(row.productId, product);
      totalSearches += Number(row.searchCount || 0);
    }
    return {
      periodDays,
      totalSearches,
      uniqueBrowsers: visitors.size,
      products: [...products.values()]
        .map(({ visitors: productVisitors, ...product }) => ({
          ...product,
          uniqueBrowsers: productVisitors.size,
        }))
        .sort((left, right) => right.searches - left.searches || right.uniqueBrowsers - left.uniqueBrowsers),
    };
  }

  async function pruneProductSearchAnalytics(retentionDate) {
    const oldRows = await firestore.collection(collectionNames.productSearches)
      .where("searchDate", "<", retentionDate)
      .get();
    const writer = firestore.bulkWriter();
    oldRows.docs.forEach((document) => writer.delete(document.ref));
    await writer.close();
  }

  return { load, save, isEmpty, recordProductSearches, getProductSearchAnalytics, pruneProductSearchAnalytics };
}
