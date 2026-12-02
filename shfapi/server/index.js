import express from "express";
import { createHash, createHmac, randomBytes, scryptSync, timingSafeEqual } from "node:crypto";
import { readFile, mkdir, rename, writeFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import { getApp, getApps, initializeApp } from "firebase-admin/app";
import { getAuth } from "firebase-admin/auth";
import { getFirestore } from "firebase-admin/firestore";
import { getStorage } from "firebase-admin/storage";
import { createFirestoreStorage } from "./firestore-storage.js";
import { storeProductImage } from "./firebase-media.js";

const app = express();
const port = Number(process.env.PORT || 3001);
const host = process.env.HOST || "0.0.0.0";
const root = path.dirname(fileURLToPath(import.meta.url));
const dataPath = process.env.DATA_FILE || path.join(root, "data.json");
const firebaseProjectId = process.env.FIREBASE_PROJECT_ID || process.env.GCLOUD_PROJECT || process.env.GOOGLE_CLOUD_PROJECT;
const configuredAppOrigins = [
  process.env.APP_ORIGIN,
  ...(process.env.APP_ORIGINS || "").split(","),
  ...(firebaseProjectId ? [
    `https://${firebaseProjectId}.web.app`,
    `https://${firebaseProjectId}.firebaseapp.com`,
  ] : []),
].map((origin) => String(origin || "").trim()).filter(Boolean);
const appOrigins = [...new Set((configuredAppOrigins.length ? configuredAppOrigins : [
  "http://localhost:5173",
  "http://localhost:5174",
])
  .map((origin) => new URL(origin).origin))];
const appOrigin = appOrigins[0];
const storageDriver = String(process.env.DB_DRIVER || (
  process.env.NODE_ENV === "production" || firebaseProjectId
    ? "firestore"
    : process.env.ORACLE_USER
      ? "oracle"
      : "json"
)).trim().toLowerCase();
if (!["json", "oracle", "firestore"].includes(storageDriver)) {
  throw new Error("DB_DRIVER must be 'json', 'oracle', or 'firestore'.");
}
if (storageDriver === "oracle" && (!process.env.ORACLE_USER || !process.env.ORACLE_PASSWORD)) {
  throw new Error("Set ORACLE_USER and ORACLE_PASSWORD to use Oracle storage.");
}
let oracleStore = null;
if (storageDriver === "oracle") {
  const { createOracleStorage } = await import("./oracle-storage.js");
  oracleStore = createOracleStorage({
    user: process.env.ORACLE_USER,
    password: process.env.ORACLE_PASSWORD,
    connectString: process.env.ORACLE_CONNECT_STRING,
    host: process.env.ORACLE_HOST,
    port: process.env.ORACLE_PORT,
    serviceName: process.env.ORACLE_SERVICE_NAME,
    privilege: process.env.ORACLE_PRIVILEGE,
    clientLibDir: process.env.ORACLE_CLIENT_LIB_DIR,
  });
}
const firebaseApp = storageDriver === "firestore"
  ? getApps().length
    ? getApp()
    : initializeApp(firebaseProjectId ? { projectId: firebaseProjectId } : undefined)
  : null;
const firebaseStore = firebaseApp ? createFirestoreStorage(getFirestore(firebaseApp)) : null;
const firebaseAuth = firebaseApp ? getAuth(firebaseApp) : null;

function firebaseStorageBucket() {
  if (!firebaseApp) return null;
  const bucketName = String(process.env.FIREBASE_STORAGE_BUCKET || "").trim();
  return bucketName
    ? getStorage(firebaseApp, `gs://${bucketName}`).bucket()
    : getStorage(firebaseApp).bucket();
}
app.disable("x-powered-by");
app.use((req, res, next) => {
  res.set({
    "X-Content-Type-Options": "nosniff",
    "X-Frame-Options": "DENY",
    "Referrer-Policy": "strict-origin-when-cross-origin",
    "Permissions-Policy": "camera=(), microphone=(), geolocation=()",
    "Cache-Control": "no-store",
  });
  if (process.env.NODE_ENV === "production") {
    res.set("Strict-Transport-Security", "max-age=31536000; includeSubDomains");
  }
  const origin = req.get("origin");
  if (origin) {
    let allowed = false;
    try {
      allowed = appOrigins.includes(new URL(origin).origin);
    } catch {
      return res.status(403).json({ error: "This origin is not allowed." });
    }
    if (!allowed) return res.status(403).json({ error: "This origin is not allowed." });
    res.set("Access-Control-Allow-Origin", origin);
    res.set("Vary", "Origin");
    res.set("Access-Control-Allow-Headers", "Authorization, Content-Type");
    res.set("Access-Control-Allow-Methods", "GET, POST, PUT, PATCH, DELETE, OPTIONS");
    if (req.method === "OPTIONS") return res.status(204).end();
  }
  next();
});
app.use(express.json({
  limit: "8mb",
  strict: true,
  verify(req, _res, buffer) {
    req.rawBody = Buffer.from(buffer);
  },
}));
app.use(asyncRoute(async (req, _res, next) => {
  req.firebaseIdentity = undefined;
  if (!firebaseAuth) return next();
  const authorization = req.headers.authorization || "";
  const match = authorization.match(/^Bearer\s+(.+)$/i);
  if (!match) return next();
  try {
    req.firebaseIdentity = await firebaseAuth.verifyIdToken(match[1]);
  } catch (error) {
    const invalidTokenCodes = new Set([
      "auth/argument-error",
      "auth/id-token-expired",
      "auth/id-token-revoked",
      "auth/invalid-id-token",
      "auth/invalid-user-token",
      "auth/tenant-id-mismatch",
      "auth/user-disabled",
      "auth/user-not-found",
    ]);
    if (!invalidTokenCodes.has(error.code)) throw error;
    req.firebaseIdentity = null;
  }
  next();
}));

const requestWindows = new Map();
function limitRequests({ limit, windowMs, key }) {
  return (req, res, next) => {
    const now = Date.now();
    const identity = `${key}:${req.ip}`;
    const current = requestWindows.get(identity);
    if (!current || current.resetAt <= now) {
      requestWindows.set(identity, { count: 1, resetAt: now + windowMs });
      return next();
    }
    if (current.count >= limit) {
      res.set("Retry-After", String(Math.ceil((current.resetAt - now) / 1000)));
      return res.status(429).json({ error: "Too many requests. Please try again later." });
    }
    current.count += 1;
    next();
  };
}
const authRateLimit = limitRequests({ limit: 10, windowMs: 15 * 60 * 1000, key: "auth" });
const paymentRateLimit = limitRequests({ limit: 20, windowMs: 15 * 60 * 1000, key: "payment" });
const webhookRateLimit = limitRequests({ limit: 120, windowMs: 60 * 1000, key: "webhook" });
const trackingRateLimit = limitRequests({ limit: 15, windowMs: 60 * 1000, key: "tracking-refresh" });
const productSearchRateLimit = limitRequests({ limit: 30, windowMs: 60 * 1000, key: "product-search" });
const supportChatRateLimit = limitRequests({ limit: 12, windowMs: 10 * 60 * 1000, key: "support-chat" });
const supportTicketRateLimit = limitRequests({ limit: 5, windowMs: 10 * 60 * 1000, key: "support-ticket" });

const catalogVersion = "traditional-foods-inr-v1";
const pexelsImage = (id) => `https://images.pexels.com/photos/${id}/pexels-photo-${id}.jpeg?auto=compress&cs=tinysrgb&w=900`;
const seedProduct = (id, name, category, imageId, description, badge = "") => ({
  id, name, category, price: 100, price500: 200, compareAt: null,
  image: pexelsImage(imageId), description, stock: 24, rating: 5, badge,
});
const seedProducts = [
  seedProduct("sweet-tiramisu", "Tiramisu", "Sweets", 29707921, "Coffee-soaked layers finished with a delicate dusting of cocoa.", "Bestseller"),
  seedProduct("sweet-apricot-delight", "Apricot Delight", "Sweets", 4963778, "A bright, fruity dessert inspired by ripe apricots."),
  seedProduct("sweet-ragi-ghee-laddu", "Ragi Ghee Laddu", "Sweets", 8659010, "Nutty ragi roasted with ghee and shaped into a traditional laddu."),
  seedProduct("sweet-coconut-ghee-laddu", "Coconut Ghee Laddu", "Sweets", 34153203, "Coconut and rich ghee come together in a soft, fragrant laddu."),
  seedProduct("sweet-rava-ghee-laddu", "Rava Ghee Laddu", "Sweets", 34153206, "Roasted rava, ghee, and a touch of sweetness in every bite."),
  seedProduct("sweet-nippattu", "Nippattu", "Sweets", 40867610, "A crisp, savoury South Indian snack with a gently spiced crunch."),
  seedProduct("sweet-kaaralu", "Kaaralu", "Sweets", 9807276, "Crunchy, savoury bites seasoned with a traditional spice blend."),
  seedProduct("sweet-motichoor-laddu", "Motichoor Laddu", "Sweets", 5878321, "Delicate golden boondi pearls shaped into a festive classic."),
  seedProduct("veg-amla-pickle", "Amla Pickle", "Veg Pickles", 8599636, "Tangy amla preserved with oil and warming spices."),
  seedProduct("veg-red-chilli-pickle", "Red Chilli Pickle", "Veg Pickles", 7812134, "Red chillies packed with a bold, savoury pickle masala."),
  seedProduct("veg-mango-pickle", "Mango Pickle", "Veg Pickles", 11584813, "Traditional mango pickle with a tangy, spiced finish.", "Bestseller"),
  seedProduct("veg-lemon-pickle", "Lemon Pickle", "Veg Pickles", 39328842, "Bright lemon pieces cured with fragrant Indian spices."),
  seedProduct("veg-gongura-pickle", "Gongura Pickle", "Veg Pickles", 8599636, "A tangy Andhra-style pickle made with gongura leaves."),
  seedProduct("veg-drumstick-pickle", "Drumstick Pickle", "Veg Pickles", 39328842, "Tender drumstick pieces preserved in a bold, spiced oil."),
  seedProduct("nonveg-boneless-chicken-pickle", "Boneless Chicken Pickle", "Non-Veg Pickles", 29684985, "Boneless chicken in a rich, aromatic pickle masala."),
  seedProduct("nonveg-chicken-pickle", "Chicken Pickle", "Non-Veg Pickles", 4224304, "A hearty chicken pickle with a savoury, spicy finish."),
  seedProduct("nonveg-mutton-pickle", "Mutton Pickle", "Non-Veg Pickles", 28674568, "Tender mutton preserved with a robust blend of spices."),
];

async function loadJsonData() {
  try {
    return JSON.parse(await readFile(dataPath, "utf8"));
  } catch (error) {
    if (error.code !== "ENOENT") throw error;
    return { products: seedProducts, orders: [], customers: [], supportTickets: [], productSearches: [] };
  }
}

async function loadData() {
  if (firebaseStore) {
    if (await firebaseStore.isEmpty()) {
      return {
        products: seedProducts,
        orders: [],
        customers: [],
        adminUsers: [],
        payments: [],
        supportTickets: [],
        productSearches: [],
      };
    }
    return firebaseStore.load();
  }
  if (!oracleStore) return loadJsonData();
  await oracleStore.initialize();
  const savedData = await oracleStore.load();
  if (savedData) return savedData;
  const importedData = await loadJsonData();
  await oracleStore.save(importedData);
  return importedData;
}

let data = await loadData();
data.payments ||= [];
data.adminUsers ||= [];
data.supportTickets ||= [];
data.productSearches ||= [];
const sessions = new Map();
const googleStates = new Map();
const googleGrants = new Map();
const paymentVerifications = new Set();
const shiprocketCreations = new Set();
let writeQueue = Promise.resolve();

async function saveData() {
  if (firebaseStore) return firebaseStore.save(data);
  if (oracleStore) return oracleStore.save(data);
  await mkdir(path.dirname(dataPath), { recursive: true });
  const temporaryPath = `${dataPath}.tmp`;
  await writeFile(temporaryPath, JSON.stringify(data, null, 2));
  await rename(temporaryPath, dataPath);
}

function persist() {
  const nextWrite = writeQueue.then(saveData);
  writeQueue = nextWrite.catch((error) => {
    console.error("Persistence queue recovered after a failed write.", error);
  });
  return nextWrite;
}

function productSearchVisitorHash(visitorId) {
  return createHash("sha256").update(`store-search-v1:${visitorId}`).digest("hex");
}

function productSearchAnalyticsFromRows(rows, periodDays = 30) {
  const firstDay = new Date(Date.now() - (periodDays - 1) * 24 * 60 * 60 * 1000).toISOString().slice(0, 10);
  const recentRows = rows.filter((row) => row.searchDate >= firstDay);
  const productsById = new Map();
  const uniqueVisitors = new Set();
  let totalSearches = 0;
  for (const row of recentRows) {
    const product = productsById.get(row.productId) || {
      productId: row.productId,
      productName: row.productName,
      searches: 0,
      visitors: new Set(),
    };
    product.searches += Number(row.searchCount);
    product.visitors.add(row.visitorHash);
    productsById.set(row.productId, product);
    uniqueVisitors.add(row.visitorHash);
    totalSearches += Number(row.searchCount);
  }
  const products = [...productsById.values()]
    .map(({ visitors, ...product }) => ({ ...product, uniqueBrowsers: visitors.size }))
    .sort((left, right) => right.searches - left.searches || right.uniqueBrowsers - left.uniqueBrowsers);
  return { periodDays, totalSearches, uniqueBrowsers: uniqueVisitors.size, products };
}

if (data.catalogVersion !== catalogVersion) {
  data = { ...data, products: seedProducts, catalogVersion };
  await persist();
}

function asyncRoute(handler) {
  return (req, res, next) => Promise.resolve(handler(req, res, next)).catch(next);
}

function safeCustomer(customer) {
  const { passwordHash, ...publicCustomer } = customer;
  return publicCustomer;
}

function createSession(email) {
  const token = randomBytes(32).toString("hex");
  sessions.set(token, { email, expiresAt: Date.now() + 8 * 60 * 60 * 1000 });
  return token;
}

function createAdminSession(adminUser) {
  const token = randomBytes(32).toString("hex");
  sessions.set(token, { adminUserId: adminUser.id, expiresAt: Date.now() + 8 * 60 * 60 * 1000 });
  return token;
}

function currentCustomer(req) {
  if (firebaseAuth) {
    const identity = req.firebaseIdentity;
    if (!identity || identity === null) return undefined;
    const profile = data.customers.find((item) =>
      item.firebaseUid === identity.uid ||
      (identity.email_verified === true &&
        item.email === String(identity.email || "").toLowerCase() &&
        (!item.firebaseUid || item.firebaseUid === identity.uid)),
    );
    if (profile) return { ...profile, role: identity.admin === true ? "admin" : "customer" };
    if (identity.admin === true) {
      return {
        id: identity.uid,
        name: identity.name || identity.email || "Administrator",
        email: String(identity.email || "").toLowerCase(),
        firebaseUid: identity.uid,
        role: "admin",
      };
    }
    return undefined;
  }
  const token = req.headers.authorization?.replace(/^Bearer\s+/i, "");
  const session = token && sessions.get(token);
  if (!session) return undefined;
  if (session.expiresAt <= Date.now()) {
    sessions.delete(token);
    return undefined;
  }
  if (session.adminUserId) return data.adminUsers.find((item) => item.id === session.adminUserId);
  return data.customers.find((item) => item.email === session.email);
}

function requireAdmin(req, res, next) {
  const customer = currentCustomer(req);
  if (!customer) return res.status(401).json({ error: "Sign in with your CRM admin account to continue." });
  if (firebaseAuth && req.firebaseIdentity?.admin !== true) {
    return res.status(403).json({ error: "CRM admin access is required for this action." });
  }
  if (customer.role !== "admin") return res.status(403).json({ error: "CRM admin access is required for this action." });
  next();
}

async function ensureFirebaseCustomer(identity, { create = false } = {}) {
  const email = String(identity.email || "").trim().toLowerCase();
  if (!identity.uid || !email) {
    throw providerError(401, "A verified Firebase email account is required.");
  }
  let customer = data.customers.find((item) => item.firebaseUid === identity.uid);
  const existingEmail = data.customers.find((item) => item.email === email);
  if (!customer && existingEmail) {
    if (identity.email_verified !== true) {
      throw providerError(403, "Verify your email address before linking this existing account.");
    }
    if (existingEmail.firebaseUid && existingEmail.firebaseUid !== identity.uid) {
      throw providerError(409, "This email address is already linked to another account.");
    }
    customer = existingEmail;
    customer.firebaseUid = identity.uid;
  }
  if (!customer && create) {
    customer = {
      id: `c-${identity.uid}`,
      firebaseUid: identity.uid,
      name: String(identity.name || email.split("@")[0]),
      email,
      phone: "",
      address: "",
      role: "customer",
      createdAt: new Date().toISOString(),
    };
    data.customers.push(customer);
  }
  if (!customer) return undefined;
  customer.role = identity.admin === true ? "admin" : "customer";
  if (identity.admin === true && !data.adminUsers.some((item) => item.firebaseUid === identity.uid)) {
    data.adminUsers.push({
      id: `a-${identity.uid}`,
      firebaseUid: identity.uid,
      username: email,
      email,
      name: customer.name,
      role: "admin",
      createdAt: customer.createdAt,
    });
  }
  return customer;
}

function isAdminEmail(email) {
  return Boolean(process.env.ADMIN_EMAIL && email === process.env.ADMIN_EMAIL.trim().toLowerCase());
}

function matchesAdminSetupKey(providedKey) {
  return matchesConfiguredSecret(providedKey, process.env.ADMIN_SETUP_KEY);
}

function matchesAdminBootstrapKey(providedKey) {
  return matchesConfiguredSecret(providedKey, process.env.ADMIN_BOOTSTRAP_KEY);
}

function matchesConfiguredSecret(providedValue, configuredValue) {
  const expected = String(configuredValue || "");
  const provided = String(providedValue || "");
  const expectedBytes = Buffer.from(expected);
  const providedBytes = Buffer.from(provided);
  return Boolean(expected && expectedBytes.length === providedBytes.length && timingSafeEqual(expectedBytes, providedBytes));
}

function hashPassword(password) {
  const salt = randomBytes(16).toString("hex");
  return `${salt}:${scryptSync(password, salt, 64).toString("hex")}`;
}

function verifyPassword(password, passwordHash) {
  const [salt, storedHash] = String(passwordHash || "").split(":");
  if (!salt || !storedHash) return false;
  const expected = Buffer.from(storedHash, "hex");
  const supplied = scryptSync(password, salt, 64);
  return expected.length === supplied.length && timingSafeEqual(supplied, expected);
}

function priceForSize(product, size) {
  return size === "500g" ? Number(product.price500 ?? product.price * 2) : Number(product.price);
}

function checkoutItems(items) {
  if (!Array.isArray(items) || !items.length || items.length > 50) {
    return { error: "Add between 1 and 50 products to your order." };
  }
  const requestedItems = new Map();
  const requestedStock = new Map();
  for (const item of items) {
    const product = data.products.find((candidate) => candidate.id === item.productId);
    const quantity = Number(item.quantity);
    const size = item.size ?? "250g";
    const requestedQuantity = (requestedStock.get(item.productId) || 0) + quantity;
    if (!product || !["250g", "500g"].includes(size) || !Number.isInteger(quantity) || quantity < 1 ||
        quantity > 99 || requestedQuantity > product.stock) {
      return { error: "One or more products are unavailable or have insufficient stock." };
    }
    requestedStock.set(product.id, requestedQuantity);
    const key = `${product.id}:${size}`;
    const line = requestedItems.get(key);
    requestedItems.set(key, { product, size, quantity: (line?.quantity || 0) + quantity });
  }
  const safeItems = [...requestedItems.values()].map(({ product, size, quantity }) => ({
    productId: product.id,
    name: product.name,
    size,
    price: Math.round(priceForSize(product, size) * 100) / 100,
    image: product.image,
    quantity,
  }));
  const total = safeItems.reduce((sum, item) => sum + item.price * item.quantity, 0);
  return { items: safeItems, total, requestedStock };
}

function normalizeShipping(body) {
  const shipping = body.shipping || {};
  const result = {
    firstName: String(shipping.firstName || "").trim(),
    lastName: String(shipping.lastName || "").trim(),
    email: String(shipping.email || "").trim().toLowerCase(),
    phone: String(shipping.phone || "").trim(),
    address1: String(shipping.address1 || "").trim(),
    address2: String(shipping.address2 || "").trim(),
    landmark: String(shipping.landmark || "").trim(),
    city: String(shipping.city || "").trim(),
    state: String(shipping.state || "").trim(),
    country: String(shipping.country || "").trim(),
    pincode: String(shipping.pincode || "").trim(),
  };
  const phoneDigits = result.phone.replace(/\D/g, "").length;
  const valid = result.firstName.length <= 80 && result.lastName.length <= 80 &&
    result.firstName.length > 0 && result.lastName.length > 0 &&
    result.email.length <= 320 && /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(result.email) &&
    result.phone.length <= 64 && phoneDigits >= 7 && phoneDigits <= 15 &&
    result.address1.length > 0 && result.address1.length <= 200 &&
    result.address2.length <= 200 && result.landmark.length <= 120 &&
    result.city.length > 0 && result.city.length <= 100 &&
    result.state.length > 0 && result.state.length <= 100 &&
    result.country.length > 0 && result.country.length <= 100 &&
    /^[\p{L}\p{N} -]{3,12}$/u.test(result.pincode);
  return valid ? result : null;
}

function formatShippingAddress(shipping) {
  return [shipping.address1, shipping.address2, shipping.landmark, shipping.city, shipping.state, shipping.country, shipping.pincode]
    .filter(Boolean)
    .join(", ");
}

function providerError(status, message) {
  const error = new Error(message);
  error.status = status;
  error.expose = true;
  return error;
}

async function razorpayRequest(route, options = {}) {
  const response = await fetch(`https://api.razorpay.com/v1${route}`, {
    ...options,
    headers: {
      Authorization: `Basic ${Buffer.from(`${process.env.RAZORPAY_KEY_ID}:${process.env.RAZORPAY_KEY_SECRET}`).toString("base64")}`,
      "Content-Type": "application/json",
      ...options.headers,
    },
    signal: AbortSignal.timeout(15000),
  });
  if (!response.ok) throw providerError(502, "Razorpay could not complete the payment request. Please try again.");
  return response.json();
}

async function finalizeCapturedPayment(payment, paymentId, capturedPayment) {
  if (capturedPayment.order_id !== payment.gatewayOrderId ||
      capturedPayment.amount !== Math.round(payment.total * 100) ||
      capturedPayment.currency !== "INR" ||
      capturedPayment.status !== "captured") {
    throw providerError(409, "Razorpay has not confirmed this payment as captured.");
  }
  if (payment.status === "paid") {
    const existingOrder = data.orders.find((order) => order.id === payment.orderId);
    if (existingOrder && payment.paymentId === paymentId) return existingOrder;
  }
  if (payment.status !== "pending") throw providerError(409, "This payment session is no longer available.");

  const stockAvailable = payment.items.every((item) => {
    const product = data.products.find((candidate) => candidate.id === item.productId);
    return product && product.stock >= item.quantity;
  });
  if (!stockAvailable) {
    const refund = await razorpayRequest(`/payments/${encodeURIComponent(paymentId)}/refund`, {
      method: "POST",
      body: JSON.stringify({ amount: capturedPayment.amount, notes: { reason: "Inventory unavailable" } }),
    });
    if (!refund.id) throw providerError(502, "Inventory changed after payment; an automatic refund could not be confirmed. Contact store support.");
    payment.status = "refunded";
    payment.paymentId = paymentId;
    await persist();
    return null;
  }
  const order = {
    id: `SHF-${randomBytes(6).toString("hex").toUpperCase()}`,
    customer: `${payment.shipping.firstName} ${payment.shipping.lastName}`.trim(),
    email: payment.shipping.email,
    address: formatShippingAddress(payment.shipping),
    shipping: payment.shipping,
    items: payment.items,
    total: payment.total,
    status: "Processing",
    paymentId,
    createdAt: new Date().toISOString(),
    trackingHistory: [{
      status: "Order confirmed",
      location: "",
      description: "Payment verified and order placed.",
      occurredAt: new Date().toISOString(),
    }],
  };
  for (const item of payment.items) {
    data.products.find((product) => product.id === item.productId).stock -= item.quantity;
  }
  data.orders.unshift(order);
  payment.status = "paid";
  payment.paymentId = paymentId;
  payment.orderId = order.id;
  try {
    await persist();
  } catch (error) {
    data.orders = data.orders.filter((candidate) => candidate.id !== order.id);
    for (const item of payment.items) {
      const product = data.products.find((candidate) => candidate.id === item.productId);
      if (product) product.stock += item.quantity;
    }
    payment.status = "pending";
    delete payment.paymentId;
    delete payment.orderId;
    throw error;
  }
  return order;
}

async function recordFailedPaymentAttempt(payment, paymentId) {
  const attempts = Array.isArray(payment.failedAttempts) ? payment.failedAttempts : [];
  if (attempts.some((attempt) => attempt.paymentId === paymentId)) {
    return { recorded: false, failedAttempts: attempts.length };
  }
  const failedPayment = await razorpayRequest(`/payments/${encodeURIComponent(paymentId)}`);
  if (failedPayment.id !== paymentId || failedPayment.order_id !== payment.gatewayOrderId || failedPayment.status !== "failed") {
    throw providerError(409, "Razorpay has not confirmed this payment as a failed attempt for the checkout.");
  }
  const reason = String(failedPayment.error_description || failedPayment.error_reason || "Payment attempt failed").slice(0, 240);
  payment.failedAttempts = [...attempts, { paymentId, createdAt: new Date().toISOString(), reason }];
  await persist();
  return { recorded: true, failedAttempts: payment.failedAttempts.length };
}

let shiprocketToken = null;
let shiprocketTokenExpiresAt = 0;
async function shiprocketRequest(route, options = {}) {
  if (!process.env.SHIPROCKET_EMAIL || !process.env.SHIPROCKET_PASSWORD) {
    throw providerError(503, "Shiprocket is not configured. Add SHIPROCKET_EMAIL and SHIPROCKET_PASSWORD to the API environment.");
  }
  if (!shiprocketToken || shiprocketTokenExpiresAt <= Date.now() + 60_000) {
    const login = await fetch("https://apiv2.shiprocket.in/v1/external/auth/login", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ email: process.env.SHIPROCKET_EMAIL, password: process.env.SHIPROCKET_PASSWORD }),
      signal: AbortSignal.timeout(15000),
    });
    if (!login.ok) throw providerError(502, "Shiprocket authentication failed. Check the API credentials.");
    const result = await login.json();
    if (typeof result.token !== "string" || !result.token) throw providerError(502, "Shiprocket did not return an access token.");
    shiprocketToken = result.token;
    shiprocketTokenExpiresAt = Date.now() + 9 * 24 * 60 * 60 * 1000;
  }
  const response = await fetch(`https://apiv2.shiprocket.in/v1/external${route}`, {
    ...options,
    headers: {
      Authorization: `Bearer ${shiprocketToken}`,
      "Content-Type": "application/json",
      ...options.headers,
    },
    signal: AbortSignal.timeout(15000),
  });
  if (!response.ok) throw providerError(502, "Shiprocket could not complete the shipping request. Please try again.");
  return response.json();
}

async function createShiprocketShipment(order) {
  if (order.status === "Cancelled" || !order.shipping) {
    throw providerError(409, "A valid shipping address is required before creating a shipment.");
  }
  if (shiprocketCreations.has(order.id)) {
    throw providerError(409, "A Shiprocket shipment is already being created.");
  }
  const shipping = order.shipping;
  shiprocketCreations.add(order.id);
  try {
    if (!order.shiprocketOrderId) {
      const channelOrderId = BigInt(`0x${order.id.slice(4)}`).toString();
      const shiprocketOrder = await shiprocketRequest("/orders/create/adhoc", {
        method: "POST",
        body: JSON.stringify({
          order_id: channelOrderId,
          order_date: new Date(order.createdAt).toISOString().slice(0, 19).replace("T", " "),
          pickup_location: process.env.SHIPROCKET_PICKUP_LOCATION || "Primary",
          channel_id: process.env.SHIPROCKET_CHANNEL_ID || undefined,
          comment: `Web order: ${order.id}`,
          billing_customer_name: shipping.firstName,
          billing_last_name: shipping.lastName,
          billing_address: shipping.address1,
          billing_address_2: [shipping.address2, shipping.landmark].filter(Boolean).join(", "),
          billing_city: shipping.city,
          billing_state: shipping.state,
          billing_country: shipping.country,
          billing_pincode: shipping.pincode,
          billing_email: shipping.email,
          billing_phone: shipping.phone,
          shipping_is_billing: true,
          order_items: order.items.map((item) => ({
            name: item.name,
            sku: item.productId,
            units: item.quantity,
            selling_price: item.price,
          })),
          payment_method: "Prepaid",
          sub_total: order.total,
          length: Number(process.env.SHIPROCKET_PACKAGE_LENGTH || 10),
          breadth: Number(process.env.SHIPROCKET_PACKAGE_BREADTH || 10),
          height: Number(process.env.SHIPROCKET_PACKAGE_HEIGHT || 5),
          weight: Number(process.env.SHIPROCKET_PACKAGE_WEIGHT || 0.5),
        }),
      });
      if (!shiprocketOrder.order_id || !shiprocketOrder.shipment_id) {
        throw providerError(502, "Shiprocket returned an incomplete shipment response.");
      }
      order.shiprocketOrderId = String(shiprocketOrder.order_id);
      order.shiprocketChannelOrderId = channelOrderId;
      order.shiprocketShipmentId = String(shiprocketOrder.shipment_id);
      order.awbCode = String(shiprocketOrder.awb_code || "");
      order.courierName = String(shiprocketOrder.courier_name || "");
      try {
        const trackingUrl = new URL(String(shiprocketOrder.track_url || ""));
        order.trackingUrl = trackingUrl.protocol === "https:" ? trackingUrl.toString() : "";
      } catch {
        order.trackingUrl = "";
      }
      await persist();
    }
    if (!order.awbCode) {
      const assignment = await shiprocketRequest("/courier/assign/awb", {
        method: "POST",
        body: JSON.stringify({ shipment_id: order.shiprocketShipmentId }),
      });
      const assignmentData = assignment.response?.data || assignment.data || {};
      if (!assignmentData.awb_code) {
        throw providerError(502, "Shiprocket created the shipment but did not assign a tracking number.");
      }
      order.awbCode = String(assignmentData.awb_code);
      order.courierName = String(assignmentData.courier_name || order.courierName || "");
      if (!order.trackingUrl) order.trackingUrl = "https://www.shiprocket.in/shipment-tracking/";
      await persist();
    }
    if (!order.pickupRequested) {
      const shipmentId = Number(order.shiprocketShipmentId);
      if (!Number.isSafeInteger(shipmentId) || shipmentId < 1) {
        throw providerError(502, "Shiprocket returned an invalid shipment ID for pickup.");
      }
      const pickup = await shiprocketRequest("/courier/generate/pickup", {
        method: "POST",
        body: JSON.stringify({ shipment_id: [shipmentId] }),
      });
      const pickupAccepted = Number(pickup.pickup_status) === 1 ||
        pickup.success === true || String(pickup.status || "").toLowerCase() === "success";
      if (!pickupAccepted) {
        throw providerError(502, "Shiprocket did not confirm the courier pickup request.");
      }
      order.pickupRequested = true;
      order.pickupRequestedAt = new Date().toISOString();
      order.trackingHistory ||= [];
      appendTrackingEvent(order, {
        status: "Pickup requested",
        location: "",
        description: "A courier pickup has been requested.",
        occurredAt: order.pickupRequestedAt,
      });
      await persist();
    }
    return order;
  } finally {
    shiprocketCreations.delete(order.id);
  }
}

async function refreshShiprocketTracking(order) {
  if (!order.awbCode) {
    throw providerError(409, "Shiprocket has not assigned a tracking number to this order yet.");
  }
  const response = await shiprocketRequest(`/courier/track/awb/${encodeURIComponent(order.awbCode)}`);
  const tracking = response.tracking_data && typeof response.tracking_data === "object"
    ? response.tracking_data
    : response;
  if (tracking.track_status === 0 || tracking.track_status === false) {
    throw providerError(409, "Shiprocket has not published tracking events for this shipment yet.");
  }
  const shipmentTracks = Array.isArray(tracking.shipment_track) ? tracking.shipment_track : [];
  const shipment = shipmentTracks[0] || {};
  const scans = Array.isArray(tracking.shipment_track_activities)
    ? tracking.shipment_track_activities
    : Array.isArray(tracking.scans) ? tracking.scans : [];
  const currentStatus = shipment.current_status || tracking.current_status || tracking.shipment_status || "";
  if (!currentStatus && !scans.length) {
    throw providerError(502, "Shiprocket returned no tracking status or scan history for this AWB.");
  }
  const trackUrl = tracking.track_url || response.track_url;
  if (trackUrl) {
    try {
      const parsedUrl = new URL(String(trackUrl));
      if (parsedUrl.protocol === "https:") order.trackingUrl = parsedUrl.toString();
    } catch {
      order.trackingUrl = order.trackingUrl || "";
    }
  }
  if (shipment.courier_name) order.courierName = String(shipment.courier_name);
  const result = await recordShiprocketTracking(order, {
    awb: order.awbCode,
    courier_name: shipment.courier_name,
    current_status: currentStatus,
    current_location: shipment.current_location || shipment.delivered_to || "",
    current_timestamp: shipment.updated_at || shipment.delivered_date || shipment.pickup_date || "",
    scans,
  });
  return result;
}

function appendTrackingEvent(order, event) {
  order.trackingHistory ||= [];
  if (event.eventId && order.trackingHistory.some((entry) => entry.eventId === event.eventId)) return false;
  const duplicate = order.trackingHistory.some((entry) =>
    entry.status === event.status && entry.location === event.location &&
    entry.occurredAt === event.occurredAt,
  );
  if (duplicate) return false;
  order.trackingHistory.push(event);
  order.trackingHistory.sort((left, right) => Date.parse(left.occurredAt) - Date.parse(right.occurredAt));
  return true;
}

async function recordShiprocketTracking(order, body) {
  const payload = body.data && typeof body.data === "object" ? body.data : body;
  const tracking = payload.tracking_data && typeof payload.tracking_data === "object"
    ? payload.tracking_data
    : payload;
  const shipment = tracking.shipment && typeof tracking.shipment === "object" ? tracking.shipment : tracking;
  const scans = Array.isArray(tracking.scans)
    ? tracking.scans
    : Array.isArray(shipment.scans)
      ? shipment.scans
      : Array.isArray(tracking.shipment_track_activities)
        ? tracking.shipment_track_activities
        : [];
  const latestScan = scans.reduce((latest, scan) => {
    if (!latest) return scan;
    const scanTime = parseShiprocketTimestamp(scan.date || scan.timestamp);
    const latestTime = parseShiprocketTimestamp(latest.date || latest.timestamp);
    return Number.isFinite(scanTime) && (!Number.isFinite(latestTime) || scanTime > latestTime) ? scan : latest;
  }, null);
  const status = String(
    tracking.current_status || tracking.shipment_status || tracking.status ||
    shipment.current_status || shipment.shipment_status || shipment.status ||
    latestScan?.["sr-status-label"] || latestScan?.activity || latestScan?.status || "",
  ).trim();
  if (!status && !scans.length) {
    throw providerError(400, "Shiprocket tracking status is missing.");
  }
  const location = String(
    tracking.current_location || tracking.location || shipment.current_location ||
    latestScan?.location || latestScan?.address || "",
  ).trim().slice(0, 255);
  const timestampValue = tracking.current_timestamp || tracking.updated_at || tracking.timestamp ||
    latestScan?.date || latestScan?.timestamp || shipment.updated_at;
  const parsedTimestamp = parseShiprocketTimestamp(timestampValue);
  const existingTimestamp = (order.trackingHistory || []).find((entry) =>
    entry.status === status && entry.location === location,
  )?.occurredAt;
  const occurredAt = Number.isFinite(parsedTimestamp)
    ? new Date(parsedTimestamp).toISOString()
    : existingTimestamp || new Date().toISOString();
  let eventAdded = false;
  for (const scan of scans) {
    const scanStatus = String(scan["sr-status-label"] || scan.activity || scan.status || "").trim();
    if (!scanStatus) continue;
    const scanLocation = String(scan.location || scan.address || "").trim().slice(0, 255);
    const scanTime = parseShiprocketTimestamp(scan.date || scan.timestamp);
    const scanOccurredAt = Number.isFinite(scanTime) ? new Date(scanTime).toISOString() : occurredAt;
    const scanEventId = `${order.id}:${scan.date || scan.timestamp || scanOccurredAt}:${scan.status || scan.activity || scanStatus}:${scanLocation}`;
    eventAdded = appendTrackingEvent(order, {
      eventId: scanEventId.slice(0, 500),
      status: scanStatus,
      location: scanLocation,
      description: String(scan.activity || scanStatus).slice(0, 500),
      occurredAt: scanOccurredAt,
    }) || eventAdded;
  }
  if (status) {
    const providerEventId = String(tracking.event_id || tracking.webhook_id || "").slice(0, 160);
    const eventId = providerEventId || `${order.id}:${status}:${occurredAt}:${location}`;
    eventAdded = appendTrackingEvent(order, {
      eventId,
      status,
      location,
      description: String(tracking.activity || latestScan?.activity || status).slice(0, 500),
      occurredAt,
    }) || eventAdded;
  }
  order.shiprocketStatus = status || String(latestScan?.["sr-status-label"] || latestScan?.activity || latestScan?.status || "");
  const nextStatus = statusFromShiprocket(status);
  const previousStatus = order.status;
  if (nextStatus === "Delivered" || (nextStatus === "Shipped" && previousStatus !== "Delivered")) {
    order.status = nextStatus;
  }
  await persist();
  if (order.status === "Delivered" && previousStatus !== "Delivered") {
    await sendShipmentNotifications(order, "delivered");
  } else if (order.status === "Shipped" && previousStatus !== "Shipped") {
    await sendShipmentNotifications(order, "dispatched");
  }
  return { order, eventAdded };
}

async function sendEmail({ to, subject, text }) {
  const apiKey = process.env.RESEND_API_KEY;
  const from = process.env.RESEND_FROM_EMAIL;
  if (!apiKey || !from) return "not_configured";
  try {
    const response = await fetch("https://api.resend.com/emails", {
      method: "POST",
      headers: { Authorization: `Bearer ${apiKey}`, "Content-Type": "application/json" },
      body: JSON.stringify({ from, to: [to], subject, text }),
      signal: AbortSignal.timeout(15000),
    });
    if (!response.ok) {
      console.error("Resend email delivery failed.", { status: response.status });
      return "failed";
    }
    return "sent";
  } catch (error) {
    console.error("Resend email request failed.", { message: error.message });
    return "failed";
  }
}

function formatOrderMessage(order) {
  return [
    `Order: ${order.id}`,
    `Customer: ${order.customer}`,
    `Items: ${order.items.map((item) => `${item.quantity} x ${item.name} (${item.size || "250g"})`).join(", ")}`,
    `Total: INR ${Number(order.total).toFixed(2)}`,
    `Status: ${order.status}`,
    ...(order.awbCode ? [`Tracking number: ${order.awbCode}`] : []),
    ...(order.courierName ? [`Courier: ${order.courierName}`] : []),
    ...(order.trackingUrl ? [`Track shipment: ${order.trackingUrl}`] : []),
  ].join("\n");
}

async function sendOrderEmails(order, subject, previous = {}) {
  const adminEmail = String(process.env.ADMIN_EMAIL || "").trim().toLowerCase();
  const customerEmail = String(order.email || "").trim().toLowerCase();
  const recipients = [...new Set([customerEmail, adminEmail].filter(Boolean))];
  const statuses = { ...previous };
  await Promise.all(recipients.map(async (to) => {
    const role = to === customerEmail ? "customer" : "admin";
    if (statuses[role] === "sent") return;
    statuses[role] = await sendEmail({
      to,
      subject,
      text: `${subject}\n\n${formatOrderMessage(order)}`,
    });
  }));
  if (customerEmail && adminEmail && customerEmail === adminEmail) statuses.admin = statuses.customer;
  return {
    customer: statuses.customer || "not_configured",
    admin: statuses.admin || "not_configured",
  };
}

function whatsappTemplateConfigured() {
  return Boolean(
    process.env.WHATSAPP_ACCESS_TOKEN &&
    process.env.WHATSAPP_PHONE_NUMBER_ID &&
    process.env.WHATSAPP_API_VERSION &&
    process.env.WHATSAPP_ORDER_TEMPLATE &&
    process.env.WHATSAPP_STATUS_TEMPLATE,
  );
}

async function sendWhatsAppTemplate(to, templateName, parameters) {
  const apiVersion = String(process.env.WHATSAPP_API_VERSION || "");
  if (!whatsappTemplateConfigured() || !to) return "not_configured";
  if (!/^v\d+\.\d+$/.test(apiVersion) || !/^[a-zA-Z0-9_]+$/.test(templateName)) {
    console.error("WhatsApp Cloud API configuration is invalid.");
    return "failed";
  }
  const phone = String(to).replace(/\D/g, "");
  if (phone.length < 7 || phone.length > 15) return "failed";
  try {
    const response = await fetch(
      `https://graph.facebook.com/${apiVersion}/${encodeURIComponent(process.env.WHATSAPP_PHONE_NUMBER_ID)}/messages`,
      {
        method: "POST",
        headers: {
          Authorization: `Bearer ${process.env.WHATSAPP_ACCESS_TOKEN}`,
          "Content-Type": "application/json",
        },
        body: JSON.stringify({
          messaging_product: "whatsapp",
          recipient_type: "individual",
          to: phone,
          type: "template",
          template: {
            name: templateName,
            language: { code: process.env.WHATSAPP_LANGUAGE_CODE || "en_US" },
            components: [{
              type: "body",
              parameters: parameters.map((text) => ({ type: "text", text: String(text || "-").slice(0, 1024) })),
            }],
          },
        }),
        signal: AbortSignal.timeout(15000),
      },
    );
    if (!response.ok) {
      console.error("WhatsApp message delivery failed.", { status: response.status });
      return "failed";
    }
    return "sent";
  } catch (error) {
    console.error("WhatsApp message request failed.", { message: error.message });
    return "failed";
  }
}

function orderWhatsAppParameters(order) {
  const items = (order.items || []).map((item) =>
    `${item.quantity} x ${item.name} (${item.size || "250g"})`,
  ).join(", ").slice(0, 900);
  const tracking = [order.awbCode, order.trackingUrl].filter(Boolean).join(" · ");
  return [
    order.id,
    order.customer,
    items || "Order items",
    `INR ${Number(order.total).toFixed(2)}`,
    order.status,
    tracking || "Tracking will be shared after courier pickup.",
  ];
}

function statusWhatsAppParameters(order) {
  const latest = (order.trackingHistory || []).at(-1);
  return [
    order.id,
    order.status,
    latest?.location || "Location update unavailable",
    [order.awbCode, order.trackingUrl].filter(Boolean).join(" · ") || "Tracking unavailable",
  ];
}

async function sendOrderWhatsApp(order, eventKey, previous = {}) {
  if (!whatsappTemplateConfigured()) {
    return {
      customer: previous.customer === "sent" ? "sent" : "not_configured",
      admin: previous.admin === "sent" ? "sent" : "not_configured",
    };
  }
  const recipients = [
    ["customer", order.shipping?.phone],
    ["admin", process.env.ADMIN_WHATSAPP_NUMBER],
  ];
  const template = eventKey === "placed"
    ? process.env.WHATSAPP_ORDER_TEMPLATE
    : process.env.WHATSAPP_STATUS_TEMPLATE;
  const parameters = eventKey === "placed"
    ? orderWhatsAppParameters(order)
    : statusWhatsAppParameters(order);
  const results = await Promise.all(recipients.map(async ([role, phone]) => [
    role,
    previous[role] === "sent" ? "sent" : await sendWhatsAppTemplate(phone, template, parameters),
  ]));
  return Object.fromEntries(results);
}

async function notifyOrderEvent(order, eventKey) {
  order.notificationStatus ||= {};
  order.notificationStatus.events ||= {};
  const previous = order.notificationStatus.events[eventKey];
  if (previous?.emails?.customer === "sent" && previous?.emails?.admin === "sent" &&
      previous?.whatsapp?.customer === "sent" && previous?.whatsapp?.admin === "sent") return previous;
  const subject = eventKey === "placed"
    ? `Order confirmed: ${order.id}`
    : `Order ${eventKey}: ${order.id}`;
  const emails = await sendOrderEmails(order, subject, previous?.emails);
  const whatsapp = await sendOrderWhatsApp(order, eventKey, previous?.whatsapp);
  const result = { emails, whatsapp, sentAt: new Date().toISOString() };
  order.notificationStatus.events[eventKey] = result;
  if (eventKey === "placed") {
    order.notificationStatus.emails = emails;
    order.notificationStatus.whatsapp = whatsapp;
  }
  await persist();
  if (emails.customer !== "sent" || emails.admin !== "sent" ||
      whatsapp.customer === "failed" || whatsapp.admin === "failed") {
    console.warn("Order notification delivery is incomplete.", { orderId: order.id, eventKey, emails, whatsapp });
  }
  return result;
}

async function processPaidOrder(order) {
  let shipment = "created";
  try {
    await createShiprocketShipment(order);
  } catch (error) {
    shipment = error.status === 503 ? "not_configured" : "failed";
    console.error("Automatic Shiprocket shipment creation failed.", {
      orderId: order.id,
      message: error.message,
    });
  }
  const notifications = await notifyOrderEvent(order, "placed");
  order.notificationStatus.shipment = shipment;
  await persist();
  return { shipment, ...notifications };
}

async function sendShipmentNotifications(order, eventKey) {
  return notifyOrderEvent(order, eventKey);
}

const apiBaseUrl = new URL(process.env.API_PUBLIC_URL || (
  firebaseProjectId ? `https://${firebaseProjectId}.web.app/api` : `http://localhost:${port}/api`
));
if (!["http:", "https:"].includes(apiBaseUrl.protocol)) {
  throw new Error("API_PUBLIC_URL must use HTTP or HTTPS.");
}
apiBaseUrl.pathname = apiBaseUrl.pathname.replace(/\/+$/, "");
const apiBase = apiBaseUrl.toString().replace(/\/+$/, "");
const apiEndpoints = [
  { method: "GET", path: "/api", access: "public", summary: "Discover API endpoints." },
  { method: "GET", path: "/api/openapi.json", access: "public", summary: "Get the OpenAPI specification." },
  { method: "GET", path: "/api/health", access: "public", summary: "Check API and storage health." },
  { method: "GET", path: "/api/products", access: "public", summary: "List products." },
  { method: "GET", path: "/api/products/:id", access: "public", summary: "Get a product." },
  { method: "POST", path: "/api/product-searches", access: "public, rate limited", summary: "Record an anonymous matching product search." },
  { method: "POST", path: "/api/products", access: "admin", summary: "Create a product." },
  { method: "PUT", path: "/api/products/:id", access: "admin", summary: "Replace a product." },
  { method: "PATCH", path: "/api/products/:id", access: "admin", summary: "Update product fields." },
  { method: "DELETE", path: "/api/products/:id", access: "admin", summary: "Delete a product." },
  { method: "POST", path: "/api/auth/register", access: "public", summary: "Register a customer." },
  { method: "POST", path: "/api/auth/login", access: "public", summary: "Sign in." },
  { method: "POST", path: "/api/auth/admin/bootstrap", access: "one-time setup key", summary: "Create the first CRM administrator." },
  { method: "GET", path: "/api/auth/me", access: "session", summary: "Get the signed-in customer." },
  { method: "POST", path: "/api/auth/logout", access: "session", summary: "Sign out." },
  { method: "GET", path: "/api/auth/google/config", access: "public", summary: "Check Google sign-in configuration." },
  { method: "GET", path: "/api/auth/google", access: "public", summary: "Start Google sign-in." },
  { method: "GET", path: "/api/auth/google/callback", access: "public", summary: "Complete Google sign-in callback." },
  { method: "POST", path: "/api/auth/google/exchange", access: "public", summary: "Exchange a Google sign-in code." },
  { method: "GET", path: "/api/customers", access: "admin", summary: "List customers." },
  { method: "POST", path: "/api/customers", access: "admin", summary: "Create a customer." },
  { method: "GET", path: "/api/customers/:id", access: "owner or admin", summary: "Get a customer profile." },
  { method: "PUT", path: "/api/customers/:id", access: "owner or admin", summary: "Replace editable customer fields." },
  { method: "PATCH", path: "/api/customers/:id", access: "owner or admin", summary: "Update editable customer fields." },
  { method: "DELETE", path: "/api/customers/:id", access: "admin", summary: "Delete a customer." },
  { method: "GET", path: "/api/orders", access: "admin, owner, or guest tracking", summary: "List or track orders." },
  { method: "POST", path: "/api/orders", access: "test-only", summary: "Legacy order route; disabled outside test mode." },
  { method: "POST", path: "/api/payments/razorpay/orders", access: "public", summary: "Create a server-priced Razorpay checkout order." },
  { method: "POST", path: "/api/payments/razorpay/verify", access: "public", summary: "Verify and finalize a Razorpay payment." },
  { method: "POST", path: "/api/payments/razorpay/failure", access: "public", summary: "Record a verified failed Razorpay payment attempt." },
  { method: "POST", path: "/api/payments/razorpay/webhook", access: "signed webhook", summary: "Process signed Razorpay payment events." },
  { method: "POST", path: "/api/orders/carrier-webhook", access: "signed webhook", summary: "Record carrier pickup and delivery tracking events." },
  { method: "POST", path: "/api/orders/:id/tracking/refresh", access: "owner or guest tracking", summary: "Refresh an order's AWB scan history from Shiprocket." },
  { method: "GET", path: "/api/crm/payment-overview", access: "admin", summary: "Get payment status counts and recent sessions." },
  { method: "GET", path: "/api/crm/search-analytics", access: "admin", summary: "Get aggregate product search analytics." },
  { method: "POST", path: "/api/support/chat", access: "public", summary: "Get an AI answer about the catalog." },
  { method: "POST", path: "/api/support/tickets", access: "public", summary: "Create a customer support ticket." },
  { method: "GET", path: "/api/support/tickets", access: "admin", summary: "List customer support tickets." },
  { method: "GET", path: "/api/orders/:id", access: "admin, owner, or guest tracking", summary: "Get an order." },
  { method: "PUT", path: "/api/orders/:id", access: "admin", summary: "Replace order status or shipping address." },
  { method: "PATCH", path: "/api/orders/:id", access: "admin", summary: "Update order status or shipping address." },
  { method: "DELETE", path: "/api/orders/:id", access: "admin", summary: "Cancel an unshipped order." },
  { method: "POST", path: "/api/orders/:id/shiprocket", access: "admin", summary: "Create a Shiprocket shipment and assign its tracking number." },
];
const openApiPaths = {};
for (const endpoint of apiEndpoints) {
  const path = endpoint.path === "/api" ? "/" : endpoint.path.slice(4).replace(/:([^/]+)/g, "{$1}");
  const operation = {
    summary: endpoint.summary,
    description: `Access: ${endpoint.access}.`,
    tags: [endpoint.path.split("/")[2] || "discovery"],
    responses: {
      "200": { description: "Request completed successfully." },
      "201": { description: "Resource created." },
      "204": { description: "Request completed without a response body." },
      default: { description: "Request failed; response includes an error message." },
    },
  };
  if (["admin", "session", "owner or admin"].includes(endpoint.access)) {
    operation.security = [{ bearerAuth: [] }];
  }
  const pathParameters = [...endpoint.path.matchAll(/:([^/]+)/g)].map(([, name]) => ({
    name,
    in: "path",
    required: true,
    schema: { type: "string" },
  }));
  if (pathParameters.length) operation.parameters = pathParameters;
  openApiPaths[path] = {
    ...openApiPaths[path],
    [endpoint.method.toLowerCase()]: operation,
  };
}
const openApiDocument = {
  openapi: "3.1.0",
  info: { title: "Siri's Home Foods API", version: "1.0.0" },
  servers: [{ url: apiBase, description: "Configured API base URL" }],
  components: {
    securitySchemes: { bearerAuth: { type: "http", scheme: "bearer" } },
  },
  paths: openApiPaths,
};

app.get("/api", (_req, res) => res.json({
  name: "Siri's Home Foods API",
  baseUrl: apiBase,
  documentation: `${apiBase}/openapi.json`,
  endpoints: apiEndpoints.map((endpoint) => ({
    ...endpoint,
    url: endpoint.path === "/api" ? apiBase : `${apiBase}${endpoint.path.slice(4)}`,
  })),
}));
app.get("/api/openapi.json", (_req, res) => res.json(openApiDocument));
app.get("/api/health", (_req, res) => res.json({ status: "ok", storage: storageDriver }));

app.get("/api/crm/payment-overview", requireAdmin, (req, res) => {
  const payments = [...data.payments].sort((a, b) => Date.parse(b.createdAt) - Date.parse(a.createdAt));
  const counts = {
    paid: payments.filter((payment) => payment.status === "paid").length,
    failed: payments.reduce((total, payment) => {
      const attempts = Array.isArray(payment.failedAttempts) ? payment.failedAttempts.length : 0;
      return total + Math.max(attempts, payment.status === "failed" ? 1 : 0);
    }, 0),
    pending: payments.filter((payment) => payment.status === "pending").length,
    refunded: payments.filter((payment) => payment.status === "refunded").length,
  };
  const recent = payments.slice(0, 8).map((payment) => ({
    receipt: payment.receipt,
    ...(payment.orderId ? { orderId: payment.orderId } : {}),
    status: payment.status,
    total: payment.total,
    createdAt: payment.createdAt,
    failureAttempts: Math.max(Array.isArray(payment.failedAttempts) ? payment.failedAttempts.length : 0, payment.status === "failed" ? 1 : 0),
  }));
  res.json({ counts, recent });
});

app.get("/api/crm/search-analytics", requireAdmin, asyncRoute(async (_req, res) => {
  const analytics = firebaseStore
    ? await firebaseStore.getProductSearchAnalytics(30)
    : oracleStore
      ? await oracleStore.getProductSearchAnalytics(30)
    : productSearchAnalyticsFromRows(data.productSearches);
  res.json(analytics);
}));

let lastProductSearchPruneAt = 0;
app.post("/api/product-searches", productSearchRateLimit, asyncRoute(async (req, res) => {
  const { query, visitorId } = req.body || {};
  if (typeof query !== "string" || typeof visitorId !== "string") {
    return res.status(400).json({ error: "A product search term and anonymous visitor ID are required." });
  }
  const normalizedQuery = query.normalize("NFKC").trim().replace(/\s+/g, " ").toLowerCase();
  if (normalizedQuery.length < 2 || normalizedQuery.length > 100 ||
      visitorId.length < 16 || visitorId.length > 100 || !/^[a-zA-Z0-9._:-]+$/.test(visitorId)) {
    return res.status(400).json({ error: "The product search term or anonymous visitor ID is invalid." });
  }
  const matchingProducts = data.products.filter((product) =>
    `${product.name} ${product.category}`.normalize("NFKC").toLowerCase().includes(normalizedQuery),
  );
  if (!matchingProducts.length) return res.json({ recorded: false, matchedProducts: 0 });

  const now = new Date();
  const searchedAt = now.toISOString();
  const searchDate = searchedAt.slice(0, 10);
  const visitorHash = productSearchVisitorHash(visitorId);
  if (firebaseStore) {
    await firebaseStore.recordProductSearches(matchingProducts, searchDate, visitorHash, normalizedQuery, searchedAt);
    for (const product of matchingProducts) {
      const existing = data.productSearches.find((entry) =>
        entry.productId === product.id && entry.searchDate === searchDate && entry.visitorHash === visitorHash,
      );
      if (existing) {
        existing.searchCount += 1;
        existing.searchTerm = normalizedQuery;
        existing.lastSearchedAt = searchedAt;
      } else {
        data.productSearches.push({
          productId: product.id,
          productName: product.name,
          searchDate,
          visitorHash,
          searchTerm: normalizedQuery,
          searchCount: 1,
          lastSearchedAt: searchedAt,
        });
      }
    }
  } else if (oracleStore) {
    await oracleStore.recordProductSearches(matchingProducts, searchDate, visitorHash, normalizedQuery, searchedAt);
  } else {
    for (const product of matchingProducts) {
      const existing = data.productSearches.find((entry) =>
        entry.productId === product.id && entry.searchDate === searchDate && entry.visitorHash === visitorHash,
      );
      if (existing) {
        existing.searchCount += 1;
        existing.searchTerm = normalizedQuery;
        existing.lastSearchedAt = searchedAt;
      } else {
        data.productSearches.push({
          productId: product.id,
          productName: product.name,
          searchDate,
          visitorHash,
          searchTerm: normalizedQuery,
          searchCount: 1,
          lastSearchedAt: searchedAt,
        });
      }
    }
    await persist();
  }

  if (Date.now() - lastProductSearchPruneAt >= 24 * 60 * 60 * 1000) {
    const retentionDate = new Date(Date.now() - 29 * 24 * 60 * 60 * 1000).toISOString().slice(0, 10);
    if (firebaseStore) {
      await firebaseStore.pruneProductSearchAnalytics(retentionDate);
      data.productSearches = data.productSearches.filter((entry) => entry.searchDate >= retentionDate);
    }
    else if (oracleStore) await oracleStore.pruneProductSearchAnalytics(retentionDate);
    else {
      data.productSearches = data.productSearches.filter((entry) => entry.searchDate >= retentionDate);
      await persist();
    }
    lastProductSearchPruneAt = Date.now();
  }
  res.json({ recorded: true, matchedProducts: matchingProducts.length });
}));

app.post("/api/support/chat", supportChatRateLimit, asyncRoute(async (req, res) => {
  const messages = req.body.messages;
  if (!process.env.OPENAI_API_KEY) {
    return res.status(503).json({ error: "AI support is not configured. Please contact the store directly." });
  }
  if (!Array.isArray(messages) || messages.length < 1 || messages.length > 10 ||
      messages.some((message) => !message || !["user", "assistant"].includes(message.role) ||
        typeof message.content !== "string" || !message.content.trim() || message.content.length > 1000) ||
      messages[messages.length - 1]?.role !== "user") {
    return res.status(400).json({ error: "Send up to 10 valid chat messages, ending with your question." });
  }
  const catalog = data.products.map((product) =>
    `${product.name} | ${product.category} | INR ${product.price} (250g), INR ${product.price500} (500g) | Stock: ${product.stock} | ${product.description}`,
  ).join("\n");
  let response;
  try {
    response = await fetch("https://api.openai.com/v1/chat/completions", {
      method: "POST",
      headers: { Authorization: `Bearer ${process.env.OPENAI_API_KEY}`, "Content-Type": "application/json" },
      body: JSON.stringify({
        model: process.env.OPENAI_MODEL || "gpt-4o-mini",
        max_tokens: 350,
        messages: [
          {
            role: "system",
            content: `You are the friendly customer-support assistant for Siri's Home Foods. Answer briefly using this catalog only: \n${catalog}\nDo not claim to change orders, process payments, or guarantee delivery. If unsure or the customer needs account-specific help, invite them to create a support ticket. Never request passwords or full payment-card details.`,
          },
          ...messages.map(({ role, content }) => ({ role, content: content.trim() })),
        ],
      }),
      signal: AbortSignal.timeout(20000),
    });
  } catch (error) {
    console.error("OpenAI support request failed.", { message: error.message });
    throw providerError(502, "Customer support is temporarily unavailable. Please try again or create a ticket.");
  }
  if (!response.ok) {
    console.error("OpenAI support request failed.", { status: response.status });
    throw providerError(502, "Customer support is temporarily unavailable. Please try again or create a ticket.");
  }
  const result = await response.json();
  const answer = result.choices?.[0]?.message?.content;
  if (typeof answer !== "string" || !answer.trim()) {
    throw providerError(502, "Customer support could not prepare an answer. Please try again or create a ticket.");
  }
  res.json({ answer: answer.trim() });
}));

app.post("/api/support/tickets", supportTicketRateLimit, asyncRoute(async (req, res) => {
  const name = String(req.body.name || "").trim();
  const email = String(req.body.email || "").trim().toLowerCase();
  const phone = String(req.body.phone || "").trim();
  const message = String(req.body.message || "").trim();
  const phoneDigits = phone.replace(/\D/g, "").length;
  if (!name || name.length > 160 || email.length > 320 || !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email) ||
      phone.length > 64 || (phone && (phoneDigits < 7 || phoneDigits > 15)) ||
      message.length < 10 || message.length > 2000) {
    return res.status(400).json({ error: "Enter your name, a valid email, an optional valid phone, and a message of 10–2000 characters." });
  }
  const ticket = {
    id: `TKT-${randomBytes(6).toString("hex").toUpperCase()}`,
    name,
    email,
    phone,
    message,
    status: "Open",
    createdAt: new Date().toISOString(),
  };
  data.supportTickets.unshift(ticket);
  try {
    await persist();
  } catch (error) {
    data.supportTickets = data.supportTickets.filter((item) => item.id !== ticket.id);
    throw error;
  }
  const adminEmail = String(process.env.ADMIN_EMAIL || "").trim().toLowerCase();
  const emailStatus = adminEmail ? await sendEmail({
    to: adminEmail,
    subject: `Customer support ticket: ${ticket.id}`,
    text: [
      `Ticket: ${ticket.id}`,
      `Customer: ${ticket.name}`,
      `Email: ${ticket.email}`,
      ...(ticket.phone ? [`Phone: ${ticket.phone}`] : []),
      `Created: ${ticket.createdAt}`,
      "",
      ticket.message,
    ].join("\n"),
  }) : "not_configured";
  if (emailStatus !== "sent") {
    console.warn("Support ticket saved but admin email notification was not sent.", { ticketId: ticket.id, emailStatus });
  }
  res.status(201).json({ ticketId: ticket.id, adminEmailStatus: emailStatus });
}));

app.get("/api/support/tickets", requireAdmin, (_req, res) => res.json(data.supportTickets));

app.get("/api/products", (_req, res) => res.json(data.products.map((product) => ({
  ...product,
  price500: Number(product.price500 ?? product.price * 2),
}))));
app.get("/api/products/:id", (req, res) => {
  const product = data.products.find((candidate) => candidate.id === req.params.id);
  if (!product) return res.status(404).json({ error: "Product not found." });
  res.json({ ...product, price500: Number(product.price500 ?? product.price * 2) });
});
app.post("/api/products", requireAdmin, asyncRoute(async (req, res) => {
  const { name, category, price, price500, image, description, stock, compareAt, badge } = req.body;
  const numericPrice = Number(price);
  const numericPrice500 = String(price500 ?? "").trim() === "" ? numericPrice * 2 : Number(price500);
  const numericStock = Number(stock ?? 0);
  if (!name?.trim() || !category?.trim() || String(price ?? "").trim() === "" || !Number.isFinite(numericPrice) || numericPrice < 0 || !Number.isFinite(numericPrice500) || numericPrice500 < 0 || !Number.isInteger(numericStock) || numericStock < 0 || !image?.trim()) {
    return res.status(400).json({ error: "Name, category, valid 250g and 500g prices, and image are required." });
  }
  const productId = `p-${randomBytes(5).toString("hex")}`;
  const storedImage = firebaseStore
    ? await storeProductImage(firebaseStorageBucket(), productId, image.trim())
    : image.trim();
  const product = {
    id: productId,
    name: name.trim(), category: category.trim(), price: numericPrice, price500: numericPrice500,
    compareAt: Number(compareAt) > 0 ? Number(compareAt) : null,
    image: storedImage,
    description: String(description || "").trim(),
    stock: numericStock, rating: 5, badge: String(badge || "").trim(),
  };
  data.products.unshift(product);
  await persist();
  res.status(201).json(product);
}));
const updateProduct = asyncRoute(async (req, res) => {
  const index = data.products.findIndex((product) => product.id === req.params.id);
  if (index < 0) return res.status(404).json({ error: "Product not found." });
  const current = data.products[index];
  const next = { ...current, ...req.body, id: current.id };
  const numericPrice = Number(next.price);
  const numericPrice500 = String(next.price500 ?? "").trim() === "" ? numericPrice * 2 : Number(next.price500);
  const numericStock = Number(next.stock ?? 0);
  if (!String(next.name || "").trim() || !String(next.category || "").trim() || !String(next.image || "").trim() || String(next.price ?? "").trim() === "" || !Number.isFinite(numericPrice) || numericPrice < 0 || !Number.isFinite(numericPrice500) || numericPrice500 < 0 || !Number.isInteger(numericStock) || numericStock < 0) {
    return res.status(400).json({ error: "Name, valid 250g and 500g prices, and image are required." });
  }
  next.name = String(next.name).trim();
  next.category = String(next.category).trim();
  next.price = numericPrice;
  next.price500 = numericPrice500;
  next.compareAt = Number(next.compareAt) > 0 ? Number(next.compareAt) : null;
  next.stock = numericStock;
  if (firebaseStore) next.image = await storeProductImage(firebaseStorageBucket(), current.id, next.image);
  data.products[index] = next;
  await persist();
  res.json(next);
});
app.put("/api/products/:id", requireAdmin, updateProduct);
app.patch("/api/products/:id", requireAdmin, updateProduct);
app.delete("/api/products/:id", requireAdmin, asyncRoute(async (req, res) => {
  const previousLength = data.products.length;
  data.products = data.products.filter((product) => product.id !== req.params.id);
  if (previousLength === data.products.length) return res.status(404).json({ error: "Product not found." });
  await persist();
  res.status(204).end();
}));

app.post("/api/auth/admin/bootstrap", authRateLimit, asyncRoute(async (req, res) => {
  if (!process.env.ADMIN_BOOTSTRAP_KEY) {
    return res.status(503).json({ error: "CRM administrator setup is not configured." });
  }
  if (!matchesAdminBootstrapKey(req.body.bootstrapKey)) {
    return res.status(403).json({ error: "Administrator setup could not be verified." });
  }
  const username = String(req.body.username || "").trim();
  const email = String(req.body.email || username).trim().toLowerCase();
  const password = String(req.body.password || "");
  const confirmPassword = String(req.body.confirmPassword || "");
  if (firebaseAuth) {
    if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)
      || password.length < 12
      || password.length > 128
      || password !== confirmPassword) {
      return res.status(400).json({ error: "Enter a valid admin email and matching passwords of 12-128 characters." });
    }
    if (data.adminUsers.some((item) => item.firebaseUid)) {
      return res.status(409).json({ error: "A Firebase CRM administrator has already been created." });
    }
    const displayName = String(req.body.name || username || email.split("@")[0]).trim();
    let authUser;
    try {
      authUser = await firebaseAuth.createUser({ email, password, displayName });
    } catch (error) {
      if (error.code === "auth/email-already-exists") {
        return res.status(409).json({ error: "This email already has a Firebase Authentication account." });
      }
      throw error;
    }
    try {
      await firebaseAuth.setCustomUserClaims(authUser.uid, { admin: true });
    } catch (error) {
      try {
        await firebaseAuth.deleteUser(authUser.uid);
      } catch (cleanupError) {
        console.error("Firebase admin bootstrap cleanup failed.", cleanupError);
      }
      throw error;
    }
    let customer = data.customers.find((item) => item.email === email);
    const previousCustomer = customer ? { ...customer } : null;
    if (customer) {
      customer.firebaseUid = authUser.uid;
      customer.name = displayName;
      customer.role = "admin";
    } else {
      customer = {
        id: `c-${authUser.uid}`,
        firebaseUid: authUser.uid,
        name: displayName,
        email,
        phone: "",
        address: "",
        role: "admin",
        createdAt: new Date().toISOString(),
      };
      data.customers.push(customer);
    }
    data.adminUsers.push({
      id: `a-${authUser.uid}`,
      firebaseUid: authUser.uid,
      username: email,
      email,
      name: displayName,
      role: "admin",
      createdAt: customer.createdAt,
    });
    try {
      await persist();
    } catch (error) {
      data.adminUsers = data.adminUsers.filter((item) => item.firebaseUid !== authUser.uid);
      if (previousCustomer) Object.assign(customer, previousCustomer);
      else data.customers = data.customers.filter((item) => item.firebaseUid !== authUser.uid);
      try {
        await firebaseAuth.deleteUser(authUser.uid);
      } catch (cleanupError) {
        console.error("Firebase admin bootstrap rollback failed.", cleanupError);
      }
      throw error;
    }
    return res.status(201).json({ customer: safeCustomer(customer) });
  }
  if (data.adminUsers.length) {
    return res.status(409).json({ error: "A CRM administrator has already been created." });
  }
  if (!/^[A-Za-z0-9._-]{3,64}$/.test(username)
    || password.length < 12
    || password.length > 128
    || password !== confirmPassword) {
    return res.status(400).json({ error: "Enter a 3-64 character username and matching passwords of 12-128 characters." });
  }

  const adminUser = {
    id: `a-${randomBytes(8).toString("hex")}`,
    name: username,
    email: "",
    username,
    passwordHash: hashPassword(password),
    role: "admin",
    createdAt: new Date().toISOString(),
  };
  data.adminUsers.push(adminUser);
  await persist();
  const token = createAdminSession(adminUser);
  res.status(201).json({ customer: safeCustomer(adminUser), token });
}));

app.post("/api/auth/register", authRateLimit, asyncRoute(async (req, res) => {
  const { firstName, lastName, email, phone, password, confirmPassword } = req.body;
  const normalizedFirstName = String(firstName || "").trim();
  const normalizedLastName = String(lastName || "").trim();
  const normalizedEmail = String(email || "").trim().toLowerCase();
  const normalizedPhone = String(phone || "").trim();
  const phoneDigits = normalizedPhone.replace(/\D/g, "").length;
  const normalizedPassword = String(password || "");
  const normalizedConfirmation = String(confirmPassword || "");
  if (!normalizedFirstName || normalizedFirstName.length > 80 || !normalizedLastName || normalizedLastName.length > 80 ||
      normalizedEmail.length > 320 || !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(normalizedEmail) ||
      normalizedPhone.length > 64 || phoneDigits < 7 || phoneDigits > 15 ||
      (!firebaseAuth && (normalizedPassword.length < 8 || normalizedPassword.length > 128 || normalizedPassword !== normalizedConfirmation))) {
    return res.status(400).json({ error: "Enter your first and last name, a valid email and phone number, and matching passwords of at least 8 characters." });
  }
  if (firebaseAuth) {
    if (!req.firebaseIdentity || req.firebaseIdentity === null) {
      return res.status(401).json({ error: "Sign in with Firebase Authentication before creating your profile." });
    }
    if (String(req.firebaseIdentity.email || "").toLowerCase() !== normalizedEmail) {
      return res.status(403).json({ error: "The signed-in Firebase email does not match this profile." });
    }
    const customer = await ensureFirebaseCustomer(req.firebaseIdentity, { create: true });
    customer.name = `${normalizedFirstName} ${normalizedLastName}`;
    customer.phone = normalizedPhone;
    await persist();
    return res.status(201).json({ customer: safeCustomer(customer) });
  }
  if (data.customers.some((customer) => customer.email === normalizedEmail)) return res.status(409).json({ error: "An account with that email already exists." });
  const passwordHash = hashPassword(normalizedPassword);
  const role = isAdminEmail(normalizedEmail) && matchesAdminSetupKey(req.body.adminSetupKey) ? "admin" : "customer";
  const customer = { id: `c-${randomBytes(5).toString("hex")}`, name: `${normalizedFirstName} ${normalizedLastName}`, email: normalizedEmail, phone: normalizedPhone, address: "", passwordHash, role, createdAt: new Date().toISOString() };
  data.customers.push(customer);
  try {
    await persist();
  } catch (error) {
    data.customers = data.customers.filter((item) => item.id !== customer.id);
    if (firebaseAuth && customer.firebaseUid) {
      try {
        await firebaseAuth.deleteUser(customer.firebaseUid);
      } catch (cleanupError) {
        console.error("Firebase customer creation rollback failed.", cleanupError);
      }
    }
    throw error;
  }
  const token = createSession(customer.email);
  res.status(201).json({ customer: safeCustomer(customer), token });
}));
app.post("/api/auth/login", authRateLimit, asyncRoute(async (req, res) => {
  if (firebaseAuth) {
    return res.status(410).json({ error: "Use Firebase Authentication to sign in." });
  }
  const password = String(req.body.password || "");
  if (password.length > 128) return res.status(401).json({ error: "Email or password is incorrect." });
  const identifier = String(req.body.username || req.body.email || "").trim().toLowerCase();
  const adminUser = data.adminUsers.find((candidate) =>
    candidate.username.toLowerCase() === identifier ||
    (candidate.email && candidate.email.toLowerCase() === identifier),
  ) || (
    identifier === String(process.env.ADMIN_EMAIL || "").trim().toLowerCase() &&
    data.adminUsers.length === 1
      ? data.adminUsers[0]
      : undefined
  );
  if (adminUser && verifyPassword(password, adminUser.passwordHash)) {
    const token = createAdminSession(adminUser);
    return res.json({ customer: safeCustomer(adminUser), token });
  }
  const email = String(req.body.email || identifier).trim().toLowerCase();
  const customer = data.customers.find((item) => item.email === email);
  if (!customer?.passwordHash) return res.status(401).json({ error: "Email or password is incorrect." });
  if (!verifyPassword(password, customer.passwordHash)) return res.status(401).json({ error: "Email or password is incorrect." });
  if (isAdminEmail(email) && matchesAdminSetupKey(req.body.adminSetupKey) && customer.role !== "admin") {
    customer.role = "admin";
    await persist();
  }
  const token = createSession(customer.email);
  res.json({ customer: safeCustomer(customer), token });
}));
app.get("/api/auth/me", asyncRoute(async (req, res) => {
  if (firebaseAuth) {
    if (!req.firebaseIdentity || req.firebaseIdentity === null) {
      return res.status(401).json({ error: "Sign in to continue." });
    }
    const customer = await ensureFirebaseCustomer(req.firebaseIdentity, { create: true });
    await persist();
    return res.json(safeCustomer(customer));
  }
  const customer = currentCustomer(req);
  if (!customer) return res.status(401).json({ error: "Sign in to continue." });
  res.json(safeCustomer(customer));
}));
app.post("/api/auth/logout", (req, res) => {
  if (firebaseAuth) return res.status(204).end();
  const token = req.headers.authorization?.replace(/^Bearer\s+/i, "");
  if (token) sessions.delete(token);
  res.status(204).end();
});
app.get("/api/auth/google/config", (_req, res) => {
  if (firebaseAuth) return res.json({ configured: true, provider: "firebase" });
  res.json({ configured: Boolean(process.env.GOOGLE_CLIENT_ID && process.env.GOOGLE_CLIENT_SECRET) });
});
app.get("/api/auth/google", authRateLimit, (req, res) => {
  if (firebaseAuth) return res.status(410).json({ error: "Use Firebase Authentication for Google sign-in." });
  if (!process.env.GOOGLE_CLIENT_ID || !process.env.GOOGLE_CLIENT_SECRET) {
    return res.status(503).json({ error: "Google sign-in is not configured yet. Add GOOGLE_CLIENT_ID and GOOGLE_CLIENT_SECRET to the API environment." });
  }
  const state = randomBytes(32).toString("hex");
  googleStates.set(state, Date.now() + 10 * 60 * 1000);
  const redirectUri = process.env.GOOGLE_REDIRECT_URI || `http://localhost:${port}/api/auth/google/callback`;
  const authorization = new URL("https://accounts.google.com/o/oauth2/v2/auth");
  authorization.search = new URLSearchParams({
    client_id: process.env.GOOGLE_CLIENT_ID,
    redirect_uri: redirectUri,
    response_type: "code",
    scope: "openid email profile",
    state,
    prompt: "select_account",
  }).toString();
  res.redirect(authorization.toString());
});
app.get("/api/auth/google/callback", asyncRoute(async (req, res) => {
  const state = String(req.query.state || "");
  const expiresAt = googleStates.get(state);
  googleStates.delete(state);
  if (!expiresAt || expiresAt < Date.now()) return res.status(400).send("Google sign-in expired. Please try again.");
  if (req.query.error || !req.query.code) return res.status(400).send("Google sign-in was not completed. Please return to the store and try again.");

  const redirectUri = process.env.GOOGLE_REDIRECT_URI || `http://localhost:${port}/api/auth/google/callback`;
  const tokenResponse = await fetch("https://oauth2.googleapis.com/token", {
    method: "POST",
    headers: { "Content-Type": "application/x-www-form-urlencoded" },
    body: new URLSearchParams({
      code: String(req.query.code),
      client_id: process.env.GOOGLE_CLIENT_ID,
      client_secret: process.env.GOOGLE_CLIENT_SECRET,
      redirect_uri: redirectUri,
      grant_type: "authorization_code",
    }),
  });
  if (!tokenResponse.ok) return res.status(502).send("Google could not verify this sign-in. Please try again.");
  const tokenBody = await tokenResponse.json();
  if (!tokenBody.id_token) return res.status(502).send("Google did not return an identity token.");

  const identityResponse = await fetch(`https://oauth2.googleapis.com/tokeninfo?id_token=${encodeURIComponent(tokenBody.id_token)}`);
  if (!identityResponse.ok) return res.status(401).send("Google could not verify this account.");
  const identity = await identityResponse.json();
  const verified = identity.aud === process.env.GOOGLE_CLIENT_ID &&
    ["accounts.google.com", "https://accounts.google.com"].includes(identity.iss) &&
    Number(identity.exp) * 1000 > Date.now() && String(identity.email_verified) === "true" &&
    /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(String(identity.email || ""));
  if (!verified) return res.status(401).send("This Google account could not be verified.");

  const email = String(identity.email).toLowerCase();
  let customer = data.customers.find((item) => item.email === email);
  if (customer) {
    customer.name ||= String(identity.name || email.split("@")[0]);
    if (isAdminEmail(email)) customer.role = "admin";
  } else {
    customer = {
      id: `c-${randomBytes(5).toString("hex")}`,
      name: String(identity.name || email.split("@")[0]),
      email,
      address: "",
      passwordHash: "",
      role: isAdminEmail(email) ? "admin" : "customer",
      createdAt: new Date().toISOString(),
    };
    data.customers.push(customer);
  }
  await persist();
  const token = createSession(email);
  const code = randomBytes(24).toString("hex");
  googleGrants.set(code, { token, expiresAt: Date.now() + 60 * 1000 });
  res.redirect(`${appOrigin}/?google_code=${encodeURIComponent(code)}`);
}));
app.post("/api/auth/google/exchange", authRateLimit, (req, res) => {
  const code = String(req.body.code || "");
  const grant = googleGrants.get(code);
  googleGrants.delete(code);
  if (!grant || grant.expiresAt < Date.now()) return res.status(401).json({ error: "Google sign-in expired. Please try again." });
  const session = sessions.get(grant.token);
  const email = session && session.expiresAt > Date.now() ? session.email : undefined;
  const customer = email && data.customers.find((item) => item.email === email);
  if (!customer) return res.status(401).json({ error: "Google sign-in could not be completed." });
  res.json({ customer: safeCustomer(customer), token: grant.token });
});

app.get("/api/customers", requireAdmin, (_req, res) => res.json(data.customers.map(safeCustomer)));
app.post("/api/customers", requireAdmin, asyncRoute(async (req, res) => {
  const body = req.body || {};
  const name = String(body.name || "").trim();
  const email = String(body.email || "").trim().toLowerCase();
  const phone = String(body.phone || "").trim();
  const address = String(body.address || "").trim();
  const password = String(body.password || "");
  const phoneDigits = phone.replace(/\D/g, "").length;
  if (!name || name.length > 161 || email.length > 320 || !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email) ||
      password.length < 8 || password.length > 128 || phone.length > 64 ||
      (phone && (phoneDigits < 7 || phoneDigits > 15))) {
    return res.status(400).json({ error: "Enter a name, valid email, password of at least 8 characters, and a valid optional phone number." });
  }
  if (data.customers.some((customer) => customer.email === email)) {
    return res.status(409).json({ error: "A customer with that email already exists." });
  }
  let customer;
  if (firebaseAuth) {
    let authUser;
    try {
      authUser = await firebaseAuth.createUser({ email, password, displayName: name });
    } catch (error) {
      if (error.code === "auth/email-already-exists") {
        return res.status(409).json({ error: "An account with that email already exists in Firebase Authentication." });
      }
      throw error;
    }
    customer = {
      id: `c-${authUser.uid}`,
      firebaseUid: authUser.uid,
      name,
      email,
      phone,
      address,
      role: "customer",
      createdAt: new Date().toISOString(),
    };
  } else {
    const salt = randomBytes(16).toString("hex");
    const passwordHash = `${salt}:${scryptSync(password, salt, 64).toString("hex")}`;
    customer = {
      id: `c-${randomBytes(5).toString("hex")}`,
      name,
      email,
      phone,
      address,
      passwordHash,
      role: "customer",
      createdAt: new Date().toISOString(),
    };
  }
  data.customers.push(customer);
  try {
    await persist();
  } catch (error) {
    data.customers = data.customers.filter((item) => item.id !== customer.id);
    if (firebaseAuth && customer.firebaseUid) {
      try {
        await firebaseAuth.deleteUser(customer.firebaseUid);
      } catch (cleanupError) {
        console.error("Firebase CRM customer rollback failed.", cleanupError);
      }
    }
    throw error;
  }
  res.status(201).json(safeCustomer(customer));
}));
function authorizedCustomer(req, res, id) {
  const requester = currentCustomer(req);
  if (!requester) {
    res.status(401).json({ error: "Sign in to access customer profiles." });
    return null;
  }
  if (requester.role !== "admin" && requester.id !== id) {
    res.status(403).json({ error: "You can only access your own customer profile." });
    return null;
  }
  const customer = data.customers.find((item) => item.id === id);
  if (!customer) {
    res.status(404).json({ error: "Customer not found." });
    return null;
  }
  return customer;
}

app.get("/api/customers/:id", (req, res) => {
  const customer = authorizedCustomer(req, res, req.params.id);
  if (customer) res.json(safeCustomer(customer));
});
const updateCustomer = asyncRoute(async (req, res) => {
  const customer = authorizedCustomer(req, res, req.params.id);
  if (!customer) return;
  const fields = Object.keys(req.body || {});
  const editableFields = ["name", "phone", "address"];
  if (!fields.length || fields.some((field) => !editableFields.includes(field))) {
    return res.status(400).json({ error: "Only name, phone, and address can be updated." });
  }
  if (Object.hasOwn(req.body, "name")) {
    if (typeof req.body.name !== "string" || !req.body.name.trim() || req.body.name.trim().length > 161) {
      return res.status(400).json({ error: "Enter a name of at most 161 characters." });
    }
    customer.name = req.body.name.trim();
  }
  if (Object.hasOwn(req.body, "phone")) {
    const phone = String(req.body.phone || "").trim();
    const digits = phone.replace(/\D/g, "").length;
    if (phone.length > 64 || (phone && (digits < 7 || digits > 15))) return res.status(400).json({ error: "Enter a valid phone number." });
    customer.phone = phone;
  }
  if (Object.hasOwn(req.body, "address")) {
    if (typeof req.body.address !== "string" || req.body.address.length > 1000) return res.status(400).json({ error: "Address must be text of at most 1000 characters." });
    customer.address = req.body.address.trim();
  }
  await persist();
  res.json(safeCustomer(customer));
});
app.put("/api/customers/:id", updateCustomer);
app.patch("/api/customers/:id", updateCustomer);
app.delete("/api/customers/:id", requireAdmin, asyncRoute(async (req, res) => {
  const index = data.customers.findIndex((customer) => customer.id === req.params.id);
  if (index < 0) return res.status(404).json({ error: "Customer not found." });
  const customer = data.customers[index];
  if (customer.role === "admin") {
    return res.status(409).json({ error: "Administrator accounts cannot be deleted through this endpoint." });
  }
  if (firebaseAuth && customer.firebaseUid) {
    await firebaseAuth.deleteUser(customer.firebaseUid);
  }
  data.customers.splice(index, 1);
  const revokedTokens = new Set();
  for (const [token, session] of sessions) {
    if (session.email === customer.email) {
      sessions.delete(token);
      revokedTokens.add(token);
    }
  }
  for (const [code, grant] of googleGrants) {
    if (revokedTokens.has(grant.token)) googleGrants.delete(code);
  }
  await persist();
  res.status(204).end();
}));

app.get("/api/orders", (req, res, next) => {
  const email = String(req.query.email || "").trim().toLowerCase();
  if (!email) return requireAdmin(req, res, () => res.json(data.orders));
  const orderId = String(req.query.id || "").trim().toUpperCase();
  const customer = currentCustomer(req);
  if (customer?.email !== email && !orderId) {
    return res.status(400).json({ error: "Sign in to your account, or enter the order number from your confirmation email." });
  }
  const orders = data.orders.filter((order) => {
    const identifiers = [
      order.id,
      order.awbCode,
      order.shiprocketOrderId,
      order.shiprocketShipmentId,
      order.shiprocketChannelOrderId,
    ].filter(Boolean).map((value) => String(value).toUpperCase());
    return order.email === email && (!orderId || identifiers.includes(orderId));
  });
  res.json(orders.map(({ address, shipping, ...order }) => order));
});
app.get("/api/orders/:id", (req, res) => {
  const order = data.orders.find((candidate) => candidate.id === req.params.id);
  if (!order) return res.status(404).json({ error: "Order not found." });
  const customer = currentCustomer(req);
  if (customer?.role !== "admin" && customer?.email !== order.email) {
    if (customer) return res.status(403).json({ error: "You can only access your own orders." });
    const email = String(req.query.email || "").trim().toLowerCase();
    if (!email) return res.status(400).json({ error: "Sign in or provide the email from your order confirmation." });
    if (email !== order.email) return res.status(404).json({ error: "Order not found." });
  }
  if (customer?.role === "admin") return res.json(order);
  const { address, shipping, ...publicOrder } = order;
  res.json(publicOrder);
});
app.post("/api/orders/:id/tracking/refresh", trackingRateLimit, asyncRoute(async (req, res) => {
  const order = data.orders.find((candidate) => candidate.id === req.params.id);
  if (!order) return res.status(404).json({ error: "Order not found." });
  const customer = currentCustomer(req);
  if (customer?.role !== "admin" && customer?.email !== order.email) {
    if (customer) return res.status(403).json({ error: "You can only access your own orders." });
    const email = String(req.query.email || "").trim().toLowerCase();
    if (!email) return res.status(400).json({ error: "Sign in or provide the email from your order confirmation." });
    if (email !== order.email) return res.status(404).json({ error: "Order not found." });
  }
  await refreshShiprocketTracking(order);
  if (customer?.role === "admin") return res.json(order);
  const { address, shipping, ...publicOrder } = order;
  res.json(publicOrder);
}));
app.post("/api/orders", asyncRoute(async (req, res) => {
  if (process.env.NODE_ENV !== "test") {
    return res.status(410).json({ error: "Direct order placement is disabled. Use the verified Razorpay checkout flow." });
  }
  const { customer, email, address } = req.body;
  const normalizedEmail = String(email || "").trim().toLowerCase();
  if (!String(customer || "").trim() || String(customer).length > 161 ||
      !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(normalizedEmail) || !String(address || "").trim() ||
      String(address).length > 1000) {
    return res.status(400).json({ error: "A customer name, valid email, and at least one product are required." });
  }
  const checkout = checkoutItems(req.body.items);
  if (checkout.error) return res.status(400).json({ error: checkout.error });
  const shipping = req.body.shipping ? normalizeShipping(req.body) : undefined;
  if (req.body.shipping && !shipping) return res.status(400).json({ error: "Enter complete, valid shipping details." });
  if (shipping && shipping.email !== normalizedEmail) return res.status(400).json({ error: "Shipping and order email addresses must match." });
  for (const [productId, quantity] of checkout.requestedStock) {
    data.products.find((product) => product.id === productId).stock -= quantity;
  }
  const order = {
    id: `SHF-${randomBytes(6).toString("hex").toUpperCase()}`,
    customer: String(customer).trim(),
    email: normalizedEmail,
    address: shipping ? formatShippingAddress(shipping) : String(address).trim(),
    ...(shipping ? { shipping } : {}),
    items: checkout.items,
    total: checkout.total,
    status: "Processing",
    createdAt: new Date().toISOString(),
  };
  data.orders.unshift(order);
  await persist();
  res.status(201).json(order);
}));

app.post("/api/payments/razorpay/orders", paymentRateLimit, asyncRoute(async (req, res) => {
  if (!process.env.RAZORPAY_KEY_ID || !process.env.RAZORPAY_KEY_SECRET) {
    return res.status(503).json({ error: "Razorpay is not configured. Add RAZORPAY_KEY_ID and RAZORPAY_KEY_SECRET to the API environment." });
  }
  const shipping = normalizeShipping(req.body);
  const checkout = checkoutItems(req.body.items);
  if (!shipping || checkout.error) {
    return res.status(400).json({ error: checkout.error || "Enter complete, valid shipping details." });
  }
  const customer = currentCustomer(req);
  if (customer?.role === "customer" && customer.email !== shipping.email) {
    return res.status(400).json({ error: "Use the email address linked to your account." });
  }
  const receipt = `SHF-${randomBytes(12).toString("hex").toUpperCase()}`;
  const amount = Math.round(checkout.total * 100);
  if (!Number.isSafeInteger(amount) || amount < 100) {
    return res.status(400).json({ error: "The order total is invalid or below the payment minimum." });
  }
  const providerOrder = await razorpayRequest("/orders", {
    method: "POST",
    body: JSON.stringify({
      amount,
      currency: "INR",
      receipt,
      notes: { customerEmail: shipping.email },
    }),
  });
  if (typeof providerOrder.id !== "string" || providerOrder.amount !== amount || providerOrder.currency !== "INR") {
    throw providerError(502, "Razorpay returned an invalid checkout order.");
  }
  data.payments = data.payments.filter((payment) =>
    Date.now() - Date.parse(payment.createdAt) < (payment.status === "pending" ? 7 : 30) * 24 * 60 * 60 * 1000,
  );
  data.payments.push({
    gatewayOrderId: providerOrder.id,
    receipt,
    total: checkout.total,
    items: checkout.items,
    shipping,
    status: "pending",
    failedAttempts: [],
    createdAt: new Date().toISOString(),
  });
  await persist();
  res.status(201).json({
    keyId: process.env.RAZORPAY_KEY_ID,
    razorpayOrderId: providerOrder.id,
    amount,
    currency: "INR",
    name: "Siri's Home Foods",
    description: "Secure checkout",
  });
}));

app.post("/api/payments/razorpay/verify", paymentRateLimit, asyncRoute(async (req, res) => {
  const { razorpayOrderId, razorpayPaymentId, razorpaySignature } = req.body;
  if (![razorpayOrderId, razorpayPaymentId, razorpaySignature].every((value) => typeof value === "string" && value.length <= 200)) {
    return res.status(400).json({ error: "Payment verification details are incomplete." });
  }
  const payment = data.payments.find((entry) => entry.gatewayOrderId === razorpayOrderId);
  if (!payment) return res.status(404).json({ error: "Payment session not found or expired. Please start checkout again." });
  const secret = process.env.RAZORPAY_KEY_SECRET;
  if (!secret) return res.status(503).json({ error: "Razorpay is not configured on the API." });
  const expected = createHmac("sha256", secret).update(`${razorpayOrderId}|${razorpayPaymentId}`).digest();
  const supplied = Buffer.from(razorpaySignature, "hex");
  if (supplied.length !== expected.length || !timingSafeEqual(supplied, expected)) {
    return res.status(400).json({ error: "Payment signature is invalid." });
  }
  if (payment.status === "paid") {
    const existingOrder = data.orders.find((order) => order.id === payment.orderId);
    if (existingOrder && payment.paymentId === razorpayPaymentId) {
      await processPaidOrder(existingOrder);
      return res.json(existingOrder);
    }
  }
  if (payment.status !== "pending") return res.status(409).json({ error: "This payment session is no longer available." });
  if (paymentVerifications.has(payment.gatewayOrderId)) return res.status(409).json({ error: "This payment is already being verified." });
  paymentVerifications.add(payment.gatewayOrderId);
  try {
    const capturedPayment = await razorpayRequest(`/payments/${encodeURIComponent(razorpayPaymentId)}`);
    const order = await finalizeCapturedPayment(payment, razorpayPaymentId, capturedPayment);
    if (!order) return res.status(409).json({ error: "The order could not be fulfilled because stock changed. A refund has been requested." });
    const notificationStatus = await processPaidOrder(order);
    res.status(201).json({ ...order, notificationStatus });
  } finally {
    paymentVerifications.delete(payment.gatewayOrderId);
  }
}));

app.post("/api/payments/razorpay/failure", paymentRateLimit, asyncRoute(async (req, res) => {
  const { razorpayOrderId, razorpayPaymentId } = req.body;
  if (![razorpayOrderId, razorpayPaymentId].every((value) => typeof value === "string" && value.length > 0 && value.length <= 200)) {
    return res.status(400).json({ error: "Payment failure details are incomplete." });
  }
  const payment = data.payments.find((entry) => entry.gatewayOrderId === razorpayOrderId);
  if (!payment) return res.status(404).json({ error: "Payment session not found or expired." });
  const result = await recordFailedPaymentAttempt(payment, razorpayPaymentId);
  res.json(result);
}));

app.post("/api/payments/razorpay/webhook", webhookRateLimit, asyncRoute(async (req, res) => {
  const secret = process.env.RAZORPAY_WEBHOOK_SECRET;
  if (!secret) return res.status(503).json({ error: "Razorpay webhook verification is not configured." });
  const signature = req.get("x-razorpay-signature") || "";
  const expected = createHmac("sha256", secret).update(req.rawBody || Buffer.alloc(0)).digest();
  const supplied = /^[\da-f]{64}$/i.test(signature) ? Buffer.from(signature, "hex") : Buffer.alloc(0);
  if (supplied.length !== expected.length || !timingSafeEqual(supplied, expected)) {
    return res.status(400).json({ error: "Razorpay webhook signature is invalid." });
  }
  if (!["payment.captured", "payment.failed"].includes(req.body.event)) return res.json({ received: true });
  const providerPayment = req.body.payload?.payment?.entity;
  if (!providerPayment || typeof providerPayment.order_id !== "string" || typeof providerPayment.id !== "string") {
    return res.status(400).json({ error: "Razorpay webhook payload is incomplete." });
  }
  const payment = data.payments.find((entry) => entry.gatewayOrderId === providerPayment.order_id);
  if (!payment) return res.json({ received: true, ignored: true });
  if (req.body.event === "payment.failed") {
    const result = await recordFailedPaymentAttempt(payment, providerPayment.id);
    return res.json({ received: true, ...result });
  }
  if (payment.status === "paid" && payment.paymentId === providerPayment.id) {
    const existingOrder = data.orders.find((order) => order.id === payment.orderId);
    if (existingOrder) await processPaidOrder(existingOrder);
    return res.json({ received: true, ...(existingOrder ? { orderId: existingOrder.id } : {}) });
  }
  if (payment.status !== "pending") return res.json({ received: true, ignored: true });
  if (paymentVerifications.has(payment.gatewayOrderId)) {
    return res.status(409).json({ error: "Payment verification is already in progress. Retry this webhook." });
  }
  paymentVerifications.add(payment.gatewayOrderId);
  try {
    const verifiedPayment = await razorpayRequest(`/payments/${encodeURIComponent(providerPayment.id)}`);
    const order = await finalizeCapturedPayment(payment, providerPayment.id, verifiedPayment);
    if (order) await processPaidOrder(order);
    res.json({ received: true, ...(order ? { orderId: order.id } : { refunded: true }) });
  } finally {
    paymentVerifications.delete(payment.gatewayOrderId);
  }
}));

function setOrderStatus(order, status) {
  if (order.status === status) return { ok: true };
  const restoreStock = order.status !== "Cancelled" && status === "Cancelled";
  const reserveStock = order.status === "Cancelled" && status !== "Cancelled";
  if (restoreStock && !["Processing", "Packed"].includes(order.status)) {
    return { ok: false, error: "Only processing or packed orders can be cancelled." };
  }
  const quantities = new Map();
  for (const item of order.items || []) {
    if (data.products.some((product) => product.id === item.productId)) {
      quantities.set(item.productId, (quantities.get(item.productId) || 0) + Number(item.quantity));
    }
  }
  if (reserveStock) {
    for (const [productId, quantity] of quantities) {
      const product = data.products.find((candidate) => candidate.id === productId);
      if (product.stock < quantity) {
        return { ok: false, error: "There is not enough stock to reopen this cancelled order." };
      }
    }
  }
  for (const [productId, quantity] of quantities) {
    const product = data.products.find((candidate) => candidate.id === productId);
    product.stock += restoreStock ? quantity : reserveStock ? -quantity : 0;
  }
  order.status = status;
  return { ok: true };
}

function statusFromShiprocket(value) {
  const status = String(value || "").trim().toLowerCase();
  if (status.includes("out for delivery")) return "Shipped";
  if (status.includes("undeliver") || status.includes("not delivered") ||
      status.includes("failed delivery") || status.includes("delivery failed")) return "";
  if (status.includes("delivered")) return "Delivered";
  if (status.includes("picked up") || status.includes("pickup complete") ||
      status.includes("in transit") || status.includes("out for delivery") ||
      status.includes("shipped") || status.includes("dispatched")) return "Shipped";
  return "";
}

function shiprocketWebhookOrder(body) {
  const payload = body.data && typeof body.data === "object" ? body.data : body;
  const shipment = payload.shipment && typeof payload.shipment === "object" ? payload.shipment : payload;
  const identifiers = [
    payload.awb,
    payload.awb_code,
    payload.awbCode,
    shipment.awb,
    shipment.awb_code,
    payload.shipment_id,
    shipment.shipment_id,
    payload.order_id,
    payload.sr_order_id,
    payload.channel_order_id,
    payload.channelOrderId,
    shipment.order_id,
  ].filter((value) => value !== undefined && value !== null).map(String);
  const identifierParts = identifiers.flatMap((identifier) => identifier.split("_"));
  return data.orders.find((order) => [
    order.awbCode,
    order.shiprocketShipmentId,
    order.shiprocketOrderId,
    order.shiprocketChannelOrderId,
    order.id,
  ].filter(Boolean).some((identifier) => {
    const candidate = String(identifier);
    return identifiers.includes(candidate) || identifierParts.includes(candidate);
  }));
}

function parseShiprocketTimestamp(value) {
  const text = String(value || "").trim();
  const indianTimestamp = text.match(/^(\d{2}) (\d{2}) (\d{4}) (\d{2}):(\d{2}):(\d{2})$/);
  if (indianTimestamp) {
    const [, day, month, year, hour, minute, second] = indianTimestamp;
    return Date.parse(`${year}-${month}-${day}T${hour}:${minute}:${second}+05:30`);
  }
  const shiprocketTimestamp = text.match(/^(\d{4})-(\d{2})-(\d{2})[ T](\d{2}):(\d{2}):(\d{2})$/);
  if (shiprocketTimestamp) {
    const [, year, month, day, hour, minute, second] = shiprocketTimestamp;
    return Date.parse(`${year}-${month}-${day}T${hour}:${minute}:${second}+05:30`);
  }
  return Date.parse(text);
}

const carrierWebhookHandler = asyncRoute(async (req, res) => {
  const secret = String(process.env.SHIPROCKET_WEBHOOK_SECRET || "");
  if (!secret) return res.status(503).json({ error: "Shiprocket webhook verification is not configured." });
  const supplied = String(req.get("x-api-key") || "").replace(/^Bearer\s+/i, "");
  const expectedBuffer = Buffer.from(secret);
  const suppliedBuffer = Buffer.from(supplied);
  if (suppliedBuffer.length !== expectedBuffer.length || !timingSafeEqual(suppliedBuffer, expectedBuffer)) {
    return res.status(401).json({ error: "Shiprocket webhook authentication failed." });
  }
  const order = shiprocketWebhookOrder(req.body || {});
  if (!order) return res.json({ received: true, ignored: true });

  const result = await recordShiprocketTracking(order, req.body || {});
  res.json({ received: true, orderId: order.id, status: order.status, eventAdded: result.eventAdded });
});
app.post("/api/orders/carrier-webhook", webhookRateLimit, carrierWebhookHandler);
app.post("/api/orders/shiprocket/webhook", webhookRateLimit, carrierWebhookHandler);

const updateOrder = asyncRoute(async (req, res) => {
  const order = data.orders.find((candidate) => candidate.id === req.params.id);
  if (!order) return res.status(404).json({ error: "Order not found." });
  const statuses = ["Processing", "Packed", "Shipped", "Delivered", "Cancelled"];
  const fields = Object.keys(req.body || {});
  const editableFields = ["status", "address"];
  if (!fields.length || fields.some((field) => !editableFields.includes(field))) {
    return res.status(400).json({ error: "Only order status and shipping address can be updated." });
  }
  if (Object.hasOwn(req.body, "status") && !statuses.includes(req.body.status)) {
    return res.status(400).json({ error: "Choose a valid order status." });
  }
  if (Object.hasOwn(req.body, "address") && typeof req.body.address !== "string") {
    return res.status(400).json({ error: "Shipping address must be text." });
  }
  const previousStatus = order.status;
  if (Object.hasOwn(req.body, "status")) {
    const transition = setOrderStatus(order, req.body.status);
    if (!transition.ok) return res.status(409).json({ error: transition.error });
    if (order.status !== previousStatus && ["Shipped", "Delivered"].includes(order.status)) {
      appendTrackingEvent(order, {
        status: order.status === "Shipped" ? "Dispatched" : "Delivered",
        location: "",
        description: `Order status updated to ${order.status}.`,
        occurredAt: new Date().toISOString(),
      });
    }
  }
  if (Object.hasOwn(req.body, "address")) order.address = req.body.address.trim();
  await persist();
  if (order.status !== previousStatus && order.status === "Shipped") {
    await sendShipmentNotifications(order, "dispatched");
  } else if (order.status !== previousStatus && order.status === "Delivered") {
    await sendShipmentNotifications(order, "delivered");
  }
  res.json(order);
});
app.put("/api/orders/:id", requireAdmin, updateOrder);
app.patch("/api/orders/:id", requireAdmin, updateOrder);
app.delete("/api/orders/:id", requireAdmin, asyncRoute(async (req, res) => {
  const order = data.orders.find((candidate) => candidate.id === req.params.id);
  if (!order) return res.status(404).json({ error: "Order not found." });
  const transition = setOrderStatus(order, "Cancelled");
  if (!transition.ok) return res.status(409).json({ error: transition.error });
  await persist();
  res.status(204).end();
}));

app.post("/api/orders/:id/shiprocket", requireAdmin, asyncRoute(async (req, res) => {
  const order = data.orders.find((candidate) => candidate.id === req.params.id);
  if (!order) return res.status(404).json({ error: "Order not found." });
  if (order.awbCode && order.pickupRequested) return res.status(409).json({ error: "A Shiprocket pickup is already requested for this order." });
  if (order.status === "Cancelled" || !order.shipping) {
    return res.status(409).json({ error: "A valid shipping address is required before creating a shipment." });
  }
  await createShiprocketShipment(order);
  res.status(201).json({
    orderId: order.id,
    shiprocketOrderId: order.shiprocketOrderId,
    shiprocketChannelOrderId: order.shiprocketChannelOrderId,
    shiprocketShipmentId: order.shiprocketShipmentId,
    awbCode: order.awbCode,
    trackingUrl: order.trackingUrl,
    courierName: order.courierName,
    pickupRequested: order.pickupRequested,
    trackingHistory: order.trackingHistory || [],
  });
}));

app.use((error, _req, res, _next) => {
  const status = Number.isInteger(error.status) && error.status >= 400 && error.status < 600 ? error.status : 500;
  console.error("API request failed.", { status, code: error.code || "UNCLASSIFIED" });
  const message = error.expose
    ? error.message
    : status === 413
      ? "The request body is too large."
      : status === 400
        ? "The request body is invalid."
        : "The server could not complete your request.";
  res.status(status).json({ error: message });
});

app.get("/", (_req, res) => res.json({
  name: "Siri's Home Foods API",
  documentation: `${apiBase}/openapi.json`,
}));

if (process.argv[1] && pathToFileURL(path.resolve(process.argv[1])).href === import.meta.url) {
  app.listen(port, host, () => console.log(`Siri's Home Foods API listening on http://${host}:${port}`));
}

export { app };
