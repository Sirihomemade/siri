# SHFAPI

The Express API serves the storefront and CRM. Production data is stored in Azure SQL tables; local development uses the JSON file in `server/data.json` by default.

## Local development and tests

Run both projects from the repository root with `npm run dev`. The API listens on port 3001. Set `DB_DRIVER=azure-sql` with Azure SQL settings to use Azure SQL locally. `npm test` runs the API integration checks.

## Azure SQL data

Azure SQL creates tables for products, customers, admins, orders, order items, payments, support tickets, product searches, and settings. Each row has typed columns and a `payload_json` column to preserve the complete app record. An old `dbo.siri_app_state` snapshot is migrated automatically at startup and retained as a backup.

Generate a portal-ready SQL schema and data import from the local JSON snapshot with `npm run export:azure-sql-import`. The file is written to the git-ignored `backups/azure-sql-import.sql`; paste it into Azure SQL Query editor. Stop the App Service during imports.

To write directly from this computer instead, run `npm run migrate:json-to-azure-sql` for a dry run and `npm run migrate:json-to-azure-sql -- --apply` to import into an empty database. Add `--replace` only when you intend to replace existing Azure data; the importer backs up the current snapshot first.

The API endpoint index is available at `/api`, with OpenAPI at `/api/openapi.json`. Provider credentials such as Razorpay and Shiprocket belong in the server environment, never in browser code.

## Azure Blob JSON backup and failover

The API can keep a complete JSON snapshot in Azure Blob Storage and use it when Azure SQL is unavailable. Set these App Service environment variables to enable it:

- `AZURE_STORAGE_ACCOUNT_URL`: `https://<storage-account>.blob.core.windows.net`
- `AZURE_STORAGE_CONTAINER`: optional; defaults to `siri-backups`
- `AZURE_STORAGE_BLOB_NAME`: optional; defaults to `app-state.json`

For local development only, `AZURE_STORAGE_CONNECTION_STRING` can be used instead of the account URL. Do not commit or share the connection string. In Azure App Service, enable the system-assigned managed identity and grant it **Storage Blob Data Contributor** on the storage account. The backend creates the container if it does not exist, so the identity needs permission to create containers at that scope.

When Blob backup is configured, the API reads the newest timestamped snapshot from SQL or Blob, writes changes to both, and retries synchronization every 15 seconds. It also keeps an atomic local JSON journal at `DATA_FILE` (defaults to `server/data.json`) for recovery if both Azure services are temporarily unavailable. Configure `DATA_FILE` to a persistent App Service path if you rely on that last-resort journal across restarts. `/api/health` reports each Azure store and returns 503 only when both checks fail. If SQL is restored, the most recent available snapshot is copied back automatically.

This is application-level failover. For protection against storage-account loss, also enable Azure Storage redundancy and blob versioning/soft delete in the Azure Portal.
