import { applicationDefault, getApps, initializeApp } from "firebase-admin/app";
import { getFirestore } from "firebase-admin/firestore";
import { getStorage } from "firebase-admin/storage";
import { createFirestoreStorage } from "../server/firestore-storage.js";
import { migrateInlineImagesToStorage } from "../server/firebase-media.js";
import { createOracleStorage } from "../server/oracle-storage.js";

const projectId = String(process.env.FIREBASE_PROJECT_ID || "").trim();
if (!projectId) throw new Error("Set FIREBASE_PROJECT_ID to the destination Firebase project.");

const oracleStore = createOracleStorage({
  user: process.env.ORACLE_USER,
  password: process.env.ORACLE_PASSWORD,
  connectString: process.env.ORACLE_CONNECT_STRING,
  host: process.env.ORACLE_HOST,
  port: process.env.ORACLE_PORT,
  serviceName: process.env.ORACLE_SERVICE_NAME,
});
const source = await oracleStore.load();
if (!source) throw new Error("The Oracle schema is empty; refusing to seed a migration from it.");

const firebaseApp = getApps().length
  ? getApps()[0]
  : initializeApp({ credential: applicationDefault(), projectId });
const destination = createFirestoreStorage(getFirestore(firebaseApp));
if (!(await destination.isEmpty())) {
  throw new Error("The destination Firestore database is not empty; migration did not write any records.");
}

const counts = {
  products: source.products.length,
  customers: source.customers.length,
  orders: source.orders.length,
  payments: source.payments.length,
  supportTickets: source.supportTickets.length,
  productSearches: source.productSearches.length,
  adminUsers: source.adminUsers.length,
};
const passwordCount = source.customers.filter((customer) => customer.passwordHash).length
  + source.adminUsers.filter((admin) => admin.passwordHash).length;
console.log(`Source record counts: ${JSON.stringify(counts)}.`);
if (passwordCount) {
  console.log(`${passwordCount} legacy password hashes will not be copied; users must create Firebase Auth credentials.`);
}

if (!process.argv.includes("--apply")) {
  console.log("Dry run only. Re-run with --apply and FIRESTORE_MIGRATION_CONFIRM set to the project ID to write.");
  process.exit(0);
}
if (process.env.FIRESTORE_MIGRATION_CONFIRM !== projectId) {
  throw new Error("For safety, set FIRESTORE_MIGRATION_CONFIRM to the exact Firebase project ID before applying.");
}

const hasInlineImages = source.products.some((product) => String(product.image || "").startsWith("data:"))
  || source.orders.some((order) => (order.items || []).some((item) => String(item.image || "").startsWith("data:")));
if (hasInlineImages) {
  const bucketName = String(process.env.FIREBASE_STORAGE_BUCKET || "").trim();
  const bucket = bucketName
    ? getStorage(firebaseApp, `gs://${bucketName}`).bucket()
    : getStorage(firebaseApp).bucket();
  await migrateInlineImagesToStorage(bucket, source);
}
await destination.save(source);
const migrated = await destination.load();
for (const collection of Object.keys(counts)) {
  if (migrated[collection].length !== counts[collection]) {
    throw new Error(`Firestore verification failed for ${collection}: expected ${counts[collection]}, got ${migrated[collection].length}.`);
  }
}
console.log(`Migration verified in Firebase project ${projectId}.`);
