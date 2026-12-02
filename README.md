# Siri's Home Foods

A responsive storefront and store-operations workspace built with React, TypeScript, Vite, and an Express REST API. The API uses Azure SQL in production and a local JSON file for development.

The reusable brand lockup is available as scalable SVG artwork in `public/siris-home-foods-logo.svg`, with a light-on-dark variant at `public/siris-home-foods-logo-light.svg`.

## Run locally

```sh
npm run setup
npm run dev
```

Open [http://localhost:5173](http://localhost:5173). The Vite development server proxies `/api` requests to the API at `http://localhost:3001`. Set `VITE_API_PROXY_TARGET` to change the local API target.

The API endpoint index is available at [http://localhost:3001/api](http://localhost:3001/api), and the OpenAPI document is at [http://localhost:3001/api/openapi.json](http://localhost:3001/api/openapi.json).

## Storage configuration

The API uses the local JSON file by default. Set `DB_DRIVER=azure-sql` and the Azure SQL connection settings for production. On first connection, the API creates normalized tables for products, customers, administrators, orders, order items, payments, support tickets, product searches, and app settings. If it finds the old `dbo.siri_app_state` snapshot, it migrates that snapshot into the new tables and leaves the old table in place as a backup.

Keep database and provider credentials in the server environment. Do not put secrets in `VITE_*` variables or browser code.

### Import the local data snapshot into Azure SQL

The local source file is `shfapi/server/data.json` and is excluded from Git. Generate a SQL import file from it with:

```powershell
npm.cmd --prefix shfapi run export:azure-sql-import
```

Open `shfapi/backups/azure-sql-import.sql`, copy its contents into the Azure SQL database **Query editor**, and run it. It creates separate SQL tables with typed columns and preserves each complete record in a `payload_json` column. It reports row counts for each table after import.

Stop the App Service first so it cannot write an older in-memory snapshot over the import. The SQL script refuses to replace existing normalized rows by default. Back up the database before changing `@ReplaceExisting = 0` to `1` if you intend to replace existing table contents. The existing `siri_app_state` table is retained as a backup if you are moving from the older single-row schema.

The SQL file contains customer/order data and password hashes. Keep it private; it is written to the git-ignored `shfapi/backups/` folder.

To import from the project folder by connecting directly from your computer instead of the portal, the Azure SQL connection settings must be in `.env`, your Entra identity must have database access, and the SQL firewall must allow your current network IP. Review the counts first:

```powershell
npm.cmd --prefix shfapi run migrate:json-to-azure-sql
```

For an empty database, stop the App Service and run:

```powershell
npm.cmd --prefix shfapi run migrate:json-to-azure-sql -- --apply
```

If Azure already has data, add `--replace` only if the local snapshot should replace it. The importer saves the current Azure rows under `shfapi/backups/` first:

```powershell
npm.cmd --prefix shfapi run migrate:json-to-azure-sql -- --apply --replace
```

Restart the App Service after a successful import. Check table counts in Azure SQL Query editor with:

```sql
SELECT 'products' AS table_name, COUNT(*) AS row_count FROM dbo.siri_products
UNION ALL SELECT 'customers', COUNT(*) FROM dbo.siri_customers
UNION ALL SELECT 'orders', COUNT(*) FROM dbo.siri_orders
UNION ALL SELECT 'order_items', COUNT(*) FROM dbo.siri_order_items
UNION ALL SELECT 'payments', COUNT(*) FROM dbo.siri_payments
UNION ALL SELECT 'support_tickets', COUNT(*) FROM dbo.siri_support_tickets
UNION ALL SELECT 'product_searches', COUNT(*) FROM dbo.siri_product_searches;
```

## Deploy through the Azure portal

The UI and API run together in one Linux Azure App Service. The root install/build scripts prepare the Vite output, and `npm start` runs Express, which serves both the API and the built UI. Use the App Service **Deployment Center** to connect the GitHub repository and branch; Azure builds and deploys from that connection.

1. In the Azure portal, create an **App Service** with Linux and the Node.js 24 runtime. Use a plan that supports production traffic.
2. In **Deployment Center**, connect the GitHub repository containing this project and select the deployment branch. Let Azure create and run its deployment workflow.
3. In App Service **Configuration → Application settings**, add `DB_DRIVER=azure-sql`, `AZURE_SQL_SERVER=shmprod.database.windows.net`, `AZURE_SQL_DATABASE=SiriHMProdDB`, `AZURE_SQL_PORT=1433`, and `NODE_ENV=production`. Add `APP_ORIGIN=https://<app-name>.azurewebsites.net` and `API_PUBLIC_URL=https://<app-name>.azurewebsites.net/api`. If using SQL authentication, also set both `AZURE_SQL_USER` and `AZURE_SQL_PASSWORD` here. If using managed identity, leave both unset. Add the Razorpay, Shiprocket, and other server settings used by the app here as needed. Do not set `HOST` or `PORT`; App Service supplies the listening port.
4. In App Service **Identity**, turn on the system-assigned managed identity and save. In the Azure SQL database **Query editor**, sign in with an Entra administrator and grant that identity database access:

   ```sql
   CREATE USER [<app-name>] FROM EXTERNAL PROVIDER;
   ALTER ROLE db_datareader ADD MEMBER [<app-name>];
   ALTER ROLE db_datawriter ADD MEMBER [<app-name>];
   ALTER ROLE db_ddladmin ADD MEMBER [<app-name>];
   ```

   The app creates its state table at startup, so the identity needs schema permissions. Restrict database networking to the App Service through the SQL server networking settings.
5. Save the app settings, restart the App Service, and open `https://<app-name>.azurewebsites.net`. Check `/api/health` to confirm the API is using `azure-sql`.

When both `AZURE_SQL_USER` and `AZURE_SQL_PASSWORD` are set, the API uses SQL authentication. When they are unset, the API uses the App Service managed identity in Azure and the default Azure credential chain locally. See Microsoft's [Node.js Azure SQL passwordless setup](https://learn.microsoft.com/en-us/azure/azure-sql/database/azure-sql-passwordless-migration-nodejs) and [Azure SQL managed identity setup](https://learn.microsoft.com/en-us/azure/azure-sql/database/azure-sql-javascript-mssql-quickstart) for the portal steps.

## Payments and shipping

The storefront checkout recalculates prices from the server catalog. The API creates Razorpay orders and only records an order after verifying a captured payment and its signature. Stock is checked again after capture; if stock changed, the API requests a refund.

Shiprocket can create shipments for paid orders and report tracking updates through its webhook. Configure Razorpay and Shiprocket credentials and webhook settings in the server environment before enabling live orders.

## Customer and store features

- Browse sweets and vegetarian or non-vegetarian pickles, with pack sizes and selectable quantities.
- Manage a shopping bag, favorites, checkout, and order tracking.
- Create customer accounts and manage delivery details.
- Manage products, inventory, orders, customers, and fulfillment in the CRM.
- Configure Razorpay checkout and Shiprocket fulfillment through server-side provider credentials.

## API and project layout

The REST API and OpenAPI document are served under `/api`. The root `package.json` orchestrates setup, local development, builds, and API checks.

```text
shfui/   React storefront and CRM
shfapi/  Express API, storage adapters, and migration tools
```

Run `npm test` from the repository root for API integration and adapter checks.
