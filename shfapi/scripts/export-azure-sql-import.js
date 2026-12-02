import { mkdir, readFile, writeFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { azureSqlSchemaStatements } from "../server/azure-sql-storage.js";

const scriptDirectory = path.dirname(fileURLToPath(import.meta.url));
const sourcePath = path.resolve(process.env.DATA_FILE || path.join(scriptDirectory, "../server/data.json"));
const outputDirectory = path.resolve(scriptDirectory, "../backups");
const outputPath = path.join(outputDirectory, "azure-sql-import.sql");
const targetDatabase = String(process.env.AZURE_SQL_DATABASE || "").trim();
if (!targetDatabase) throw new Error("Set AZURE_SQL_DATABASE before generating the import SQL.");
const data = JSON.parse(await readFile(sourcePath, "utf8"));

for (const name of ["products", "orders", "customers"]) {
  if (!Array.isArray(data[name])) throw new Error(`Source JSON must contain a ${name} array.`);
}
for (const name of ["products", "orders", "customers", "adminUsers", "payments", "supportTickets", "productSearches"]) {
  if (!Array.isArray(data[name])) data[name] = [];
}

const payload = JSON.stringify(data).replaceAll("'", "''");
const schema = azureSqlSchemaStatements.map((statement) => `${statement};`).join("\n\n");
const safeTargetDatabase = targetDatabase.replaceAll("'", "''");
const sql = `-- Generated from ${path.basename(sourcePath)}. Contains customer/order data and password hashes; keep this file private.
-- The app uses these normalized tables. The payload_json columns preserve every original record field.
-- The default protects existing Azure rows. Set @ReplaceExisting = 1 only after backing up data you intend to replace.
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() <> N'${safeTargetDatabase}'
  THROW 51002, 'Run this script in the configured Azure SQL database: ${safeTargetDatabase}.', 1;

DECLARE @ReplaceExisting bit = 0;
DECLARE @Payload nvarchar(max) = N'${payload}';

IF ISJSON(@Payload) <> 1
  THROW 51000, 'The import payload is not valid JSON.', 1;

${schema}

DECLARE @HasExistingData bit = CASE WHEN
  EXISTS (SELECT 1 FROM dbo.siri_products)
  OR EXISTS (SELECT 1 FROM dbo.siri_customers)
  OR EXISTS (SELECT 1 FROM dbo.siri_admin_users)
  OR EXISTS (SELECT 1 FROM dbo.siri_orders)
  OR EXISTS (SELECT 1 FROM dbo.siri_payments)
  OR EXISTS (SELECT 1 FROM dbo.siri_support_tickets)
  OR EXISTS (SELECT 1 FROM dbo.siri_product_searches)
  OR EXISTS (SELECT 1 FROM dbo.siri_app_settings)
  THEN 1 ELSE 0 END;

IF @HasExistingData = 1 AND @ReplaceExisting = 0
  THROW 51001, 'Azure already has normalized app data. Back it up and set @ReplaceExisting = 1 only if replacement is intended.', 1;

BEGIN TRY
  BEGIN TRANSACTION;

  IF @HasExistingData = 1
  BEGIN
    DELETE FROM dbo.siri_order_items;
    DELETE FROM dbo.siri_orders;
    DELETE FROM dbo.siri_products;
    DELETE FROM dbo.siri_customers;
    DELETE FROM dbo.siri_admin_users;
    DELETE FROM dbo.siri_payments;
    DELETE FROM dbo.siri_support_tickets;
    DELETE FROM dbo.siri_product_searches;
    DELETE FROM dbo.siri_app_settings;
  END;

  INSERT INTO dbo.siri_products
    (sort_order,id,name,category,price,price500,compare_at,image,description,stock,rating,badge,payload_json)
  SELECT TRY_CONVERT(int,p.[key]),x.id,x.name,x.category,x.price,x.price500,x.compare_at,x.image,x.description,x.stock,x.rating,x.badge,p.value
  FROM OPENJSON(@Payload,'$.products') p
  CROSS APPLY OPENJSON(p.value) WITH (
    id nvarchar(100) '$.id', name nvarchar(255) '$.name', category nvarchar(100) '$.category',
    price decimal(18,2) '$.price', price500 decimal(18,2) '$.price500', compare_at decimal(18,2) '$.compareAt',
    image nvarchar(max) '$.image', description nvarchar(max) '$.description', stock int '$.stock',
    rating decimal(6,2) '$.rating', badge nvarchar(255) '$.badge'
  ) x;

  INSERT INTO dbo.siri_customers
    (sort_order,id,name,email,username,phone,address,password_hash,role,created_at,payload_json)
  SELECT TRY_CONVERT(int,c.[key]),x.id,x.name,x.email,x.username,x.phone,x.address,x.password_hash,x.role,x.created_at,c.value
  FROM OPENJSON(@Payload,'$.customers') c
  CROSS APPLY OPENJSON(c.value) WITH (
    id nvarchar(100) '$.id', name nvarchar(255) '$.name', email nvarchar(320) '$.email',
    username nvarchar(191) '$.username', phone nvarchar(64) '$.phone', address nvarchar(max) '$.address',
    password_hash nvarchar(255) '$.passwordHash', role nvarchar(32) '$.role', created_at nvarchar(40) '$.createdAt'
  ) x;

  INSERT INTO dbo.siri_admin_users
    (sort_order,id,name,email,username,password_hash,role,created_at,payload_json)
  SELECT TRY_CONVERT(int,a.[key]),x.id,x.name,x.email,x.username,x.password_hash,x.role,x.created_at,a.value
  FROM OPENJSON(@Payload,'$.adminUsers') a
  CROSS APPLY OPENJSON(a.value) WITH (
    id nvarchar(100) '$.id', name nvarchar(255) '$.name', email nvarchar(320) '$.email',
    username nvarchar(191) '$.username', password_hash nvarchar(255) '$.passwordHash',
    role nvarchar(32) '$.role', created_at nvarchar(40) '$.createdAt'
  ) x;

  INSERT INTO dbo.siri_orders
    (sort_order,id,customer,email,address,total,status,created_at,shipping_json,payload_json)
  SELECT TRY_CONVERT(int,o.[key]),x.id,x.customer,x.email,x.address,x.total,x.status,x.created_at,
    JSON_QUERY(o.value,'$.shipping'),o.value
  FROM OPENJSON(@Payload,'$.orders') o
  CROSS APPLY OPENJSON(o.value) WITH (
    id nvarchar(100) '$.id', customer nvarchar(255) '$.customer', email nvarchar(320) '$.email',
    address nvarchar(max) '$.address', total decimal(18,2) '$.total', status nvarchar(32) '$.status',
    created_at nvarchar(40) '$.createdAt'
  ) x;

  INSERT INTO dbo.siri_order_items
    (order_id,item_index,product_id,name,item_size,price,image,quantity,payload_json)
  SELECT JSON_VALUE(o.value,'$.id'),TRY_CONVERT(int,i.[key]),x.product_id,x.name,x.item_size,x.price,x.image,x.quantity,i.value
  FROM OPENJSON(@Payload,'$.orders') o
  CROSS APPLY OPENJSON(o.value,'$.items') i
  CROSS APPLY OPENJSON(i.value) WITH (
    product_id nvarchar(100) '$.productId', name nvarchar(255) '$.name', item_size nvarchar(32) '$.size',
    price decimal(18,2) '$.price', image nvarchar(max) '$.image', quantity int '$.quantity'
  ) x;

  INSERT INTO dbo.siri_payments
    (sort_order,gateway_order_id,receipt,total,status,payment_id,order_id,created_at,payload_json)
  SELECT TRY_CONVERT(int,p.[key]),COALESCE(x.gateway_order_id,x.id),x.receipt,x.total,x.status,x.payment_id,x.order_id,x.created_at,p.value
  FROM OPENJSON(@Payload,'$.payments') p
  CROSS APPLY OPENJSON(p.value) WITH (
    gateway_order_id nvarchar(200) '$.gatewayOrderId', id nvarchar(200) '$.id', receipt nvarchar(200) '$.receipt',
    total decimal(18,2) '$.total', status nvarchar(32) '$.status', payment_id nvarchar(200) '$.paymentId',
    order_id nvarchar(100) '$.orderId', created_at nvarchar(40) '$.createdAt'
  ) x;

  INSERT INTO dbo.siri_support_tickets
    (sort_order,id,name,email,phone,message,status,created_at,payload_json)
  SELECT TRY_CONVERT(int,t.[key]),x.id,x.name,x.email,x.phone,x.message,x.status,x.created_at,t.value
  FROM OPENJSON(@Payload,'$.supportTickets') t
  CROSS APPLY OPENJSON(t.value) WITH (
    id nvarchar(100) '$.id', name nvarchar(255) '$.name', email nvarchar(320) '$.email',
    phone nvarchar(64) '$.phone', message nvarchar(max) '$.message', status nvarchar(32) '$.status',
    created_at nvarchar(40) '$.createdAt'
  ) x;

  INSERT INTO dbo.siri_product_searches
    (sort_order,product_id,product_name,search_date,visitor_hash,search_term,search_count,last_searched_at,payload_json)
  SELECT TRY_CONVERT(int,s.[key]),x.product_id,x.product_name,x.search_date,x.visitor_hash,x.search_term,x.search_count,x.last_searched_at,s.value
  FROM OPENJSON(@Payload,'$.productSearches') s
  CROSS APPLY OPENJSON(s.value) WITH (
    product_id nvarchar(100) '$.productId', product_name nvarchar(255) '$.productName',
    search_date nvarchar(10) '$.searchDate', visitor_hash nvarchar(64) '$.visitorHash',
    search_term nvarchar(100) '$.searchTerm', search_count int '$.searchCount', last_searched_at nvarchar(40) '$.lastSearchedAt'
  ) x;

  IF JSON_VALUE(@Payload,'$.catalogVersion') IS NOT NULL
    INSERT INTO dbo.siri_app_settings (setting_key,setting_value)
    VALUES (N'catalogVersion',JSON_VALUE(@Payload,'$.catalogVersion'));

  COMMIT TRANSACTION;
END TRY
BEGIN CATCH
  IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
  THROW;
END CATCH;

SELECT 'products' AS table_name, COUNT(*) AS row_count FROM dbo.siri_products
UNION ALL SELECT 'customers', COUNT(*) FROM dbo.siri_customers
UNION ALL SELECT 'admin_users', COUNT(*) FROM dbo.siri_admin_users
UNION ALL SELECT 'orders', COUNT(*) FROM dbo.siri_orders
UNION ALL SELECT 'order_items', COUNT(*) FROM dbo.siri_order_items
UNION ALL SELECT 'payments', COUNT(*) FROM dbo.siri_payments
UNION ALL SELECT 'support_tickets', COUNT(*) FROM dbo.siri_support_tickets
UNION ALL SELECT 'product_searches', COUNT(*) FROM dbo.siri_product_searches;
`;

await mkdir(outputDirectory, { recursive: true });
await writeFile(outputPath, sql, "utf8");
console.log(`Created ${outputPath}`);
console.log(JSON.stringify({
  products: data.products.length,
  orders: data.orders.length,
  customers: data.customers.length,
  adminUsers: data.adminUsers.length,
  payments: data.payments.length,
  supportTickets: data.supportTickets.length,
  productSearches: data.productSearches.length,
}));
