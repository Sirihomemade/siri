import mysql from "mysql2/promise";
import { readFileSync } from "node:fs";
import { isIP } from "node:net";
import { createOracleStorage } from "../server/oracle-storage.js";

const requiredEnvironment = [
  "MIGRATION_MYSQL_HOST",
  "MIGRATION_MYSQL_USER",
  "MIGRATION_MYSQL_DATABASE",
  "ORACLE_USER",
  "ORACLE_PASSWORD",
];
const missingEnvironment = requiredEnvironment.filter((key) => !process.env[key]);
if (missingEnvironment.length) {
  throw new Error(`Missing migration settings: ${missingEnvironment.join(", ")}.`);
}

function resolveMysqlSsl(host, caPath = "") {
  const hostname = String(host).trim().toLowerCase().replace(/^\[|\]$/g, "");
  const ipVersion = isIP(hostname);
  const loopback = hostname === "localhost"
    || (ipVersion === 4 && hostname.startsWith("127."))
    || (ipVersion === 6 && hostname === "::1");
  if (caPath) return { ca: readFileSync(caPath), rejectUnauthorized: true };
  return loopback ? undefined : { rejectUnauthorized: true };
}

function mapProduct(row) {
  return {
    id: row.id,
    name: row.name,
    category: row.category,
    price: Number(row.price),
    price500: Number(row.price500),
    compareAt: row.compare_at === null ? null : Number(row.compare_at),
    image: row.image,
    description: row.description,
    stock: Number(row.stock),
    rating: Number(row.rating),
    badge: row.badge,
  };
}

function mapCustomer(row) {
  return {
    id: row.id,
    name: row.name,
    email: row.email,
    ...(row.username ? { username: row.username } : {}),
    phone: row.phone,
    address: row.address,
    passwordHash: row.password_hash,
    role: row.role,
    createdAt: row.created_at,
  };
}

async function loadMysqlData(pool) {
  const [productRows] = await pool.query("SELECT * FROM siri_products ORDER BY sort_order");
  const [customerRows] = await pool.query("SELECT * FROM siri_customers ORDER BY sort_order");
  const [orderRows] = await pool.query("SELECT * FROM siri_orders ORDER BY sort_order");
  const [itemRows] = await pool.query("SELECT * FROM siri_order_items ORDER BY order_id, sort_order");
  const [metadataRows] = await pool.query("SELECT order_id, metadata_json FROM siri_order_metadata");
  const [paymentRows] = await pool.query("SELECT payment_json FROM siri_payment_sessions");
  const [settings] = await pool.execute(
    "SELECT setting_value FROM siri_settings WHERE setting_key = ?",
    ["catalogVersion"],
  );
  const itemsByOrder = new Map();
  for (const row of itemRows) {
    const items = itemsByOrder.get(row.order_id) || [];
    items.push({
      productId: row.product_id,
      name: row.name,
      size: row.size,
      price: Number(row.price),
      image: row.image,
      quantity: Number(row.quantity),
    });
    itemsByOrder.set(row.order_id, items);
  }

  const orders = orderRows.map((row) => ({
    id: row.id,
    customer: row.customer,
    email: row.email,
    address: row.address,
    items: itemsByOrder.get(row.id) || [],
    total: Number(row.total),
    status: row.status,
    createdAt: row.created_at,
  }));
  const metadataByOrder = new Map(metadataRows.map((row) => [row.order_id, JSON.parse(row.metadata_json)]));
  for (const order of orders) Object.assign(order, metadataByOrder.get(order.id) || {});

  return {
    products: productRows.map(mapProduct),
    customers: customerRows.map(mapCustomer),
    orders,
    payments: paymentRows.map((row) => JSON.parse(row.payment_json)),
    catalogVersion: settings[0]?.setting_value || "",
  };
}

const mysqlPort = Number(process.env.MIGRATION_MYSQL_PORT || 3306);
if (!Number.isInteger(mysqlPort) || mysqlPort < 1 || mysqlPort > 65535) {
  throw new Error("MIGRATION_MYSQL_PORT must be a valid TCP port.");
}
const mysqlSsl = resolveMysqlSsl(process.env.MIGRATION_MYSQL_HOST, process.env.MIGRATION_MYSQL_SSL_CA);
const oracleStore = createOracleStorage({
  user: process.env.ORACLE_USER,
  password: process.env.ORACLE_PASSWORD,
  connectString: process.env.ORACLE_CONNECT_STRING,
  host: process.env.ORACLE_HOST,
  port: process.env.ORACLE_PORT,
  serviceName: process.env.ORACLE_SERVICE_NAME,
  privilege: process.env.ORACLE_PRIVILEGE,
  clientLibDir: process.env.ORACLE_CLIENT_LIB_DIR,
});
const mysqlPool = mysql.createPool({
  host: process.env.MIGRATION_MYSQL_HOST,
  port: mysqlPort,
  user: process.env.MIGRATION_MYSQL_USER,
  password: process.env.MIGRATION_MYSQL_PASSWORD,
  database: process.env.MIGRATION_MYSQL_DATABASE,
  waitForConnections: true,
  connectionLimit: 2,
  ...(mysqlSsl ? { ssl: mysqlSsl } : {}),
});

try {
  await oracleStore.initialize();
  if (!await oracleStore.isEmpty()) {
    throw new Error("Oracle schema is not empty. Refusing to overwrite existing Oracle data.");
  }

  const data = await loadMysqlData(mysqlPool);
  await oracleStore.save(data);
  const imported = await oracleStore.load();
  if (!imported
    || imported.products.length !== data.products.length
    || imported.customers.length !== data.customers.length
    || imported.orders.length !== data.orders.length
    || imported.payments.length !== data.payments.length) {
    throw new Error("Oracle migration verification failed; imported record counts do not match.");
  }
  console.log(`Migrated ${imported.products.length} products, ${imported.customers.length} customers, ${imported.orders.length} orders, and ${imported.payments.length} payment sessions.`);
} finally {
  await mysqlPool.end();
  await oracleStore.close();
}
