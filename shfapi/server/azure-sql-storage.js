import sql from "mssql";

export function createAzureSqlConfig(environment = process.env) {
  const server = String(environment.AZURE_SQL_SERVER || "").trim();
  const database = String(environment.AZURE_SQL_DATABASE || "").trim();
  const username = String(environment.AZURE_SQL_USER || "").trim();
  const password = String(environment.AZURE_SQL_PASSWORD || "");
  const port = Number(environment.AZURE_SQL_PORT || 1433);
  const isAppService = Boolean(environment.WEBSITE_SITE_NAME);

  if (!server || server.includes("://") || server.includes("/")) {
    throw new Error("Set AZURE_SQL_SERVER to the Azure SQL server hostname.");
  }
  if (!database) throw new Error("Set AZURE_SQL_DATABASE to the Azure SQL database name.");
  if (!Number.isInteger(port) || port < 1 || port > 65535) {
    throw new Error("AZURE_SQL_PORT must be a valid TCP port.");
  }
  if (Boolean(username) !== Boolean(password)) {
    throw new Error("Set both AZURE_SQL_USER and AZURE_SQL_PASSWORD, or leave both unset to use Azure identity.");
  }

  const authentication = username
    ? { user: username, password }
    : isAppService
      ? { authentication: { type: "azure-active-directory-msi-app-service", options: {} } }
      : { authentication: { type: "azure-active-directory-default", options: {} } };

  return {
    server,
    database,
    port,
    ...authentication,
    options: { encrypt: true, trustServerCertificate: false },
    pool: { min: 0, max: 10, idleTimeoutMillis: 30000 },
  };
}

export const azureSqlSchemaStatements = [
  `IF OBJECT_ID(N'dbo.siri_products', N'U') IS NULL
   CREATE TABLE dbo.siri_products (
     sort_order INT NOT NULL,
     id NVARCHAR(100) NOT NULL PRIMARY KEY,
     name NVARCHAR(255) NOT NULL,
     category NVARCHAR(100) NOT NULL,
     price DECIMAL(18,2) NOT NULL,
     price500 DECIMAL(18,2) NOT NULL,
     compare_at DECIMAL(18,2) NULL,
     image NVARCHAR(MAX) NOT NULL,
     description NVARCHAR(MAX) NULL,
     stock INT NOT NULL,
     rating DECIMAL(6,2) NOT NULL,
     badge NVARCHAR(255) NULL,
     payload_json NVARCHAR(MAX) NOT NULL
   )`,
  `IF OBJECT_ID(N'dbo.siri_customers', N'U') IS NULL
   CREATE TABLE dbo.siri_customers (
     sort_order INT NOT NULL,
     id NVARCHAR(100) NOT NULL PRIMARY KEY,
     name NVARCHAR(255) NOT NULL,
     email NVARCHAR(320) NOT NULL,
     username NVARCHAR(191) NULL,
     phone NVARCHAR(64) NULL,
     address NVARCHAR(MAX) NULL,
     password_hash NVARCHAR(255) NULL,
     role NVARCHAR(32) NOT NULL,
     created_at NVARCHAR(40) NULL,
     payload_json NVARCHAR(MAX) NOT NULL
   )`,
  `IF OBJECT_ID(N'dbo.siri_admin_users', N'U') IS NULL
   CREATE TABLE dbo.siri_admin_users (
     sort_order INT NOT NULL,
     id NVARCHAR(100) NOT NULL PRIMARY KEY,
     name NVARCHAR(255) NOT NULL,
     email NVARCHAR(320) NULL,
     username NVARCHAR(191) NOT NULL,
     password_hash NVARCHAR(255) NOT NULL,
     role NVARCHAR(32) NOT NULL,
     created_at NVARCHAR(40) NULL,
     payload_json NVARCHAR(MAX) NOT NULL
   )`,
  `IF OBJECT_ID(N'dbo.siri_orders', N'U') IS NULL
   CREATE TABLE dbo.siri_orders (
     sort_order INT NOT NULL,
     id NVARCHAR(100) NOT NULL PRIMARY KEY,
     customer NVARCHAR(255) NOT NULL,
     email NVARCHAR(320) NOT NULL,
     address NVARCHAR(MAX) NULL,
     total DECIMAL(18,2) NOT NULL,
     status NVARCHAR(32) NOT NULL,
     created_at NVARCHAR(40) NULL,
     shipping_json NVARCHAR(MAX) NULL,
     payload_json NVARCHAR(MAX) NOT NULL
   )`,
  `IF OBJECT_ID(N'dbo.siri_order_items', N'U') IS NULL
   CREATE TABLE dbo.siri_order_items (
     order_id NVARCHAR(100) NOT NULL,
     item_index INT NOT NULL,
     product_id NVARCHAR(100) NULL,
     name NVARCHAR(255) NOT NULL,
     item_size NVARCHAR(32) NULL,
     price DECIMAL(18,2) NOT NULL,
     image NVARCHAR(MAX) NULL,
     quantity INT NOT NULL,
     payload_json NVARCHAR(MAX) NOT NULL,
     CONSTRAINT PK_siri_order_items PRIMARY KEY (order_id, item_index),
     CONSTRAINT FK_siri_order_items_order FOREIGN KEY (order_id)
       REFERENCES dbo.siri_orders (id) ON DELETE CASCADE
   )`,
  `IF OBJECT_ID(N'dbo.siri_payments', N'U') IS NULL
   CREATE TABLE dbo.siri_payments (
     sort_order INT NOT NULL,
     gateway_order_id NVARCHAR(200) NOT NULL PRIMARY KEY,
     receipt NVARCHAR(200) NULL,
     total DECIMAL(18,2) NOT NULL,
     status NVARCHAR(32) NOT NULL,
     payment_id NVARCHAR(200) NULL,
     order_id NVARCHAR(100) NULL,
     created_at NVARCHAR(40) NULL,
     payload_json NVARCHAR(MAX) NOT NULL
   )`,
  `IF OBJECT_ID(N'dbo.siri_support_tickets', N'U') IS NULL
   CREATE TABLE dbo.siri_support_tickets (
     sort_order INT NOT NULL,
     id NVARCHAR(100) NOT NULL PRIMARY KEY,
     name NVARCHAR(255) NOT NULL,
     email NVARCHAR(320) NOT NULL,
     phone NVARCHAR(64) NULL,
     message NVARCHAR(MAX) NOT NULL,
     status NVARCHAR(32) NOT NULL,
     created_at NVARCHAR(40) NULL,
     payload_json NVARCHAR(MAX) NOT NULL
   )`,
  `IF OBJECT_ID(N'dbo.siri_product_searches', N'U') IS NULL
   CREATE TABLE dbo.siri_product_searches (
     sort_order INT NOT NULL,
     product_id NVARCHAR(100) NOT NULL,
     product_name NVARCHAR(255) NOT NULL,
     search_date NVARCHAR(10) NOT NULL,
     visitor_hash NVARCHAR(64) NOT NULL,
     search_term NVARCHAR(100) NOT NULL,
     search_count INT NOT NULL,
     last_searched_at NVARCHAR(40) NOT NULL,
     payload_json NVARCHAR(MAX) NOT NULL,
     CONSTRAINT PK_siri_product_searches PRIMARY KEY (product_id, search_date, visitor_hash)
   )`,
  `IF OBJECT_ID(N'dbo.siri_app_settings', N'U') IS NULL
   CREATE TABLE dbo.siri_app_settings (
     setting_key NVARCHAR(100) NOT NULL PRIMARY KEY,
     setting_value NVARCHAR(MAX) NULL
   )`,
];

const parsePayload = (value) => JSON.parse(value);
const asText = (value) => value === undefined || value === null ? null : String(value);
const bindText = (request, name, value, type = sql.NVarChar(sql.MAX)) =>
  request.input(name, type, asText(value));
const bindPayload = (request, name, value) =>
  request.input(name, sql.NVarChar(sql.MAX), JSON.stringify(value));

function ensureCollections(data) {
  for (const name of ["products", "customers", "adminUsers", "orders", "payments", "supportTickets", "productSearches"]) {
    if (!Array.isArray(data[name])) data[name] = [];
  }
  return data;
}

export function createAzureSqlStorage(pool) {
  async function initialize() {
    await pool.connect();
    for (const statement of azureSqlSchemaStatements) {
      await pool.request().query(statement);
    }

    const legacyTable = await pool.request().query(
      "SELECT OBJECT_ID(N'dbo.siri_app_state', N'U') AS table_id",
    );
    if (!legacyTable.recordset[0]?.table_id) return;

    const relationalRows = await pool.request().query(`
      SELECT CASE WHEN
        EXISTS (SELECT 1 FROM dbo.siri_products)
        OR EXISTS (SELECT 1 FROM dbo.siri_customers)
        OR EXISTS (SELECT 1 FROM dbo.siri_admin_users)
        OR EXISTS (SELECT 1 FROM dbo.siri_orders)
        OR EXISTS (SELECT 1 FROM dbo.siri_payments)
        OR EXISTS (SELECT 1 FROM dbo.siri_support_tickets)
        OR EXISTS (SELECT 1 FROM dbo.siri_product_searches)
        OR EXISTS (SELECT 1 FROM dbo.siri_app_settings)
        THEN 1 ELSE 0 END AS has_data
    `);
    if (relationalRows.recordset[0]?.has_data) return;

    const legacy = await pool.request().query(
      "SELECT payload FROM dbo.siri_app_state WHERE id = 1",
    );
    const payload = legacy.recordset[0]?.payload;
    if (payload) await save(ensureCollections(parsePayload(payload)));
  }

  async function loadSnapshot() {
    const transaction = new sql.Transaction(pool);
    await transaction.begin(sql.ISOLATION_LEVEL.SERIALIZABLE);
    try {
      const request = () => transaction.request();
      const products = await request().query("SELECT payload_json FROM dbo.siri_products ORDER BY sort_order");
      const customers = await request().query("SELECT payload_json FROM dbo.siri_customers ORDER BY sort_order");
      const adminUsers = await request().query("SELECT payload_json FROM dbo.siri_admin_users ORDER BY sort_order");
      const orders = await request().query("SELECT id, payload_json FROM dbo.siri_orders ORDER BY sort_order");
      const orderItems = await request().query("SELECT order_id, payload_json FROM dbo.siri_order_items ORDER BY order_id, item_index");
      const payments = await request().query("SELECT payload_json FROM dbo.siri_payments ORDER BY sort_order");
      const supportTickets = await request().query("SELECT payload_json FROM dbo.siri_support_tickets ORDER BY sort_order");
      const productSearches = await request().query("SELECT payload_json FROM dbo.siri_product_searches ORDER BY sort_order");
      const settings = await request().query("SELECT setting_key, setting_value FROM dbo.siri_app_settings");
      await transaction.commit();

      const hasData = [products, customers, adminUsers, orders, payments, supportTickets, productSearches]
        .some((result) => result.recordset.length > 0) || settings.recordset.length > 0;
      if (!hasData) return null;

      const itemsByOrder = new Map();
      for (const row of orderItems.recordset) {
        const items = itemsByOrder.get(row.order_id) || [];
        items.push(parsePayload(row.payload_json));
        itemsByOrder.set(row.order_id, items);
      }
      const loadedOrders = orders.recordset.map((row) => ({
        ...parsePayload(row.payload_json),
        items: itemsByOrder.get(row.id) || [],
      }));
      const settingsByKey = Object.fromEntries(settings.recordset.map((row) => [row.setting_key, row.setting_value]));
      return {
        updatedAt: settingsByKey.snapshotUpdatedAt || new Date(0).toISOString(),
        data: {
        products: products.recordset.map((row) => parsePayload(row.payload_json)),
        customers: customers.recordset.map((row) => parsePayload(row.payload_json)),
        adminUsers: adminUsers.recordset.map((row) => parsePayload(row.payload_json)),
        orders: loadedOrders,
        payments: payments.recordset.map((row) => parsePayload(row.payload_json)),
        supportTickets: supportTickets.recordset.map((row) => parsePayload(row.payload_json)),
        productSearches: productSearches.recordset.map((row) => parsePayload(row.payload_json)),
        catalogVersion: settingsByKey.catalogVersion || "",
        },
      };
    } catch (error) {
      await transaction.rollback();
      throw error;
    }
  }

  async function load() {
    return (await loadSnapshot())?.data ?? null;
  }

  async function ping() {
    await pool.request().query("SELECT 1 AS database_connected");
  }

  async function save(inputData, updatedAt = new Date().toISOString()) {
    const data = ensureCollections({ ...inputData });
    const transaction = new sql.Transaction(pool);
    await transaction.begin();
    try {
      for (const table of ["siri_order_items", "siri_orders", "siri_products", "siri_customers", "siri_admin_users", "siri_payments", "siri_support_tickets", "siri_product_searches", "siri_app_settings"]) {
        await transaction.request().query(`DELETE FROM dbo.${table}`);
      }

      for (const [index, product] of data.products.entries()) {
        const request = transaction.request();
        request.input("sort_order", sql.Int, index);
        bindText(request, "id", product.id, sql.NVarChar(100));
        bindText(request, "name", product.name, sql.NVarChar(255));
        bindText(request, "category", product.category, sql.NVarChar(100));
        request.input("price", sql.Decimal(18, 2), Number(product.price || 0));
        request.input("price500", sql.Decimal(18, 2), Number(product.price500 ?? Number(product.price || 0) * 2));
        request.input("compare_at", sql.Decimal(18, 2), product.compareAt ?? null);
        bindText(request, "image", product.image);
        bindText(request, "description", product.description);
        request.input("stock", sql.Int, Number(product.stock || 0));
        request.input("rating", sql.Decimal(6, 2), Number(product.rating || 0));
        bindText(request, "badge", product.badge, sql.NVarChar(255));
        bindPayload(request, "payload_json", product);
        await request.query(`INSERT INTO dbo.siri_products
          (sort_order,id,name,category,price,price500,compare_at,image,description,stock,rating,badge,payload_json)
          VALUES (@sort_order,@id,@name,@category,@price,@price500,@compare_at,@image,@description,@stock,@rating,@badge,@payload_json)`);
      }

      for (const [index, customer] of data.customers.entries()) {
        const request = transaction.request();
        request.input("sort_order", sql.Int, index);
        bindText(request, "id", customer.id, sql.NVarChar(100));
        bindText(request, "name", customer.name, sql.NVarChar(255));
        bindText(request, "email", customer.email, sql.NVarChar(320));
        bindText(request, "username", customer.username, sql.NVarChar(191));
        bindText(request, "phone", customer.phone, sql.NVarChar(64));
        bindText(request, "address", customer.address);
        bindText(request, "password_hash", customer.passwordHash, sql.NVarChar(255));
        bindText(request, "role", customer.role, sql.NVarChar(32));
        bindText(request, "created_at", customer.createdAt, sql.NVarChar(40));
        bindPayload(request, "payload_json", customer);
        await request.query(`INSERT INTO dbo.siri_customers
          (sort_order,id,name,email,username,phone,address,password_hash,role,created_at,payload_json)
          VALUES (@sort_order,@id,@name,@email,@username,@phone,@address,@password_hash,@role,@created_at,@payload_json)`);
      }

      for (const [index, admin] of data.adminUsers.entries()) {
        const request = transaction.request();
        request.input("sort_order", sql.Int, index);
        bindText(request, "id", admin.id, sql.NVarChar(100));
        bindText(request, "name", admin.name || admin.username, sql.NVarChar(255));
        bindText(request, "email", admin.email, sql.NVarChar(320));
        bindText(request, "username", admin.username, sql.NVarChar(191));
        bindText(request, "password_hash", admin.passwordHash, sql.NVarChar(255));
        bindText(request, "role", admin.role || "admin", sql.NVarChar(32));
        bindText(request, "created_at", admin.createdAt, sql.NVarChar(40));
        bindPayload(request, "payload_json", admin);
        await request.query(`INSERT INTO dbo.siri_admin_users
          (sort_order,id,name,email,username,password_hash,role,created_at,payload_json)
          VALUES (@sort_order,@id,@name,@email,@username,@password_hash,@role,@created_at,@payload_json)`);
      }

      for (const [index, order] of data.orders.entries()) {
        const request = transaction.request();
        request.input("sort_order", sql.Int, index);
        bindText(request, "id", order.id, sql.NVarChar(100));
        bindText(request, "customer", order.customer, sql.NVarChar(255));
        bindText(request, "email", order.email, sql.NVarChar(320));
        bindText(request, "address", order.address);
        request.input("total", sql.Decimal(18, 2), Number(order.total || 0));
        bindText(request, "status", order.status, sql.NVarChar(32));
        bindText(request, "created_at", order.createdAt, sql.NVarChar(40));
        bindPayload(request, "shipping_json", order.shipping ?? null);
        bindPayload(request, "payload_json", order);
        await request.query(`INSERT INTO dbo.siri_orders
          (sort_order,id,customer,email,address,total,status,created_at,shipping_json,payload_json)
          VALUES (@sort_order,@id,@customer,@email,@address,@total,@status,@created_at,@shipping_json,@payload_json)`);

        for (const [itemIndex, item] of (order.items || []).entries()) {
          const itemRequest = transaction.request();
          bindText(itemRequest, "order_id", order.id, sql.NVarChar(100));
          itemRequest.input("item_index", sql.Int, itemIndex);
          bindText(itemRequest, "product_id", item.productId, sql.NVarChar(100));
          bindText(itemRequest, "name", item.name, sql.NVarChar(255));
          bindText(itemRequest, "item_size", item.size, sql.NVarChar(32));
          itemRequest.input("price", sql.Decimal(18, 2), Number(item.price || 0));
          bindText(itemRequest, "image", item.image);
          itemRequest.input("quantity", sql.Int, Number(item.quantity || 0));
          bindPayload(itemRequest, "payload_json", item);
          await itemRequest.query(`INSERT INTO dbo.siri_order_items
            (order_id,item_index,product_id,name,item_size,price,image,quantity,payload_json)
            VALUES (@order_id,@item_index,@product_id,@name,@item_size,@price,@image,@quantity,@payload_json)`);
        }
      }

      for (const [index, payment] of data.payments.entries()) {
        const request = transaction.request();
        request.input("sort_order", sql.Int, index);
        bindText(request, "gateway_order_id", payment.gatewayOrderId || payment.id, sql.NVarChar(200));
        bindText(request, "receipt", payment.receipt, sql.NVarChar(200));
        request.input("total", sql.Decimal(18, 2), Number(payment.total || 0));
        bindText(request, "status", payment.status, sql.NVarChar(32));
        bindText(request, "payment_id", payment.paymentId, sql.NVarChar(200));
        bindText(request, "order_id", payment.orderId, sql.NVarChar(100));
        bindText(request, "created_at", payment.createdAt, sql.NVarChar(40));
        bindPayload(request, "payload_json", payment);
        await request.query(`INSERT INTO dbo.siri_payments
          (sort_order,gateway_order_id,receipt,total,status,payment_id,order_id,created_at,payload_json)
          VALUES (@sort_order,@gateway_order_id,@receipt,@total,@status,@payment_id,@order_id,@created_at,@payload_json)`);
      }

      for (const [index, ticket] of data.supportTickets.entries()) {
        const request = transaction.request();
        request.input("sort_order", sql.Int, index);
        bindText(request, "id", ticket.id, sql.NVarChar(100));
        bindText(request, "name", ticket.name, sql.NVarChar(255));
        bindText(request, "email", ticket.email, sql.NVarChar(320));
        bindText(request, "phone", ticket.phone, sql.NVarChar(64));
        bindText(request, "message", ticket.message);
        bindText(request, "status", ticket.status, sql.NVarChar(32));
        bindText(request, "created_at", ticket.createdAt, sql.NVarChar(40));
        bindPayload(request, "payload_json", ticket);
        await request.query(`INSERT INTO dbo.siri_support_tickets
          (sort_order,id,name,email,phone,message,status,created_at,payload_json)
          VALUES (@sort_order,@id,@name,@email,@phone,@message,@status,@created_at,@payload_json)`);
      }

      for (const [index, search] of data.productSearches.entries()) {
        const request = transaction.request();
        request.input("sort_order", sql.Int, index);
        bindText(request, "product_id", search.productId, sql.NVarChar(100));
        bindText(request, "product_name", search.productName, sql.NVarChar(255));
        bindText(request, "search_date", search.searchDate, sql.NVarChar(10));
        bindText(request, "visitor_hash", search.visitorHash, sql.NVarChar(64));
        bindText(request, "search_term", search.searchTerm, sql.NVarChar(100));
        request.input("search_count", sql.Int, Number(search.searchCount || 0));
        bindText(request, "last_searched_at", search.lastSearchedAt, sql.NVarChar(40));
        bindPayload(request, "payload_json", search);
        await request.query(`INSERT INTO dbo.siri_product_searches
          (sort_order,product_id,product_name,search_date,visitor_hash,search_term,search_count,last_searched_at,payload_json)
          VALUES (@sort_order,@product_id,@product_name,@search_date,@visitor_hash,@search_term,@search_count,@last_searched_at,@payload_json)`);
      }

      if (data.catalogVersion) {
        await transaction.request()
          .input("setting_key", sql.NVarChar(100), "catalogVersion")
          .input("setting_value", sql.NVarChar(sql.MAX), String(data.catalogVersion))
          .query("INSERT INTO dbo.siri_app_settings (setting_key,setting_value) VALUES (@setting_key,@setting_value)");
      }

      await transaction.request()
        .input("setting_key", sql.NVarChar(100), "snapshotUpdatedAt")
        .input("setting_value", sql.NVarChar(sql.MAX), updatedAt)
        .query("INSERT INTO dbo.siri_app_settings (setting_key,setting_value) VALUES (@setting_key,@setting_value)");

      await transaction.commit();
    } catch (error) {
      await transaction.rollback();
      throw error;
    }
  }

  return { initialize, load, loadSnapshot, save, ping };
}

export function createAzureSqlPool(environment = process.env) {
  return new sql.ConnectionPool(createAzureSqlConfig(environment));
}
