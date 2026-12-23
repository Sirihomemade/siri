# ShmApi

Single-project ASP.NET Core Web API targeting .NET 10, organized with Clean
Architecture-style folders under `src/`.

## Layout

```text
ShmApi/
├── ShmApi.csproj
├── ShmApi.sln
├── appsettings*.json
└── src/
    ├── Config/          Authentication and infrastructure registration
    ├── Controllers/     Auth, health, product, and Shiprocket API endpoints
    ├── Data/            EF Core context and product entity
    ├── Integrations/    Razorpay and Shiprocket clients and API gateways
    ├── Middleware/      RFC 7807 exception handling
    ├── Models/          API request/response records
    ├── Notifications/   Notification contract and message model
    ├── Services/        Product, image storage, and token services
    ├── Tests/           xUnit tests (opt-in so test tooling is not published)
    └── Utilities/       JWT token implementation
```

## Run

Install the .NET 10 SDK and configure local Oracle credentials as described in
[Configuration](#configuration), then run:

```powershell
dotnet restore ShmApi.sln
dotnet test ShmApi.sln -p:IncludeTests=true
dotnet run --project ShmApi.csproj
```

Development uses Oracle, matching the local Oracle database. Production uses
Azure SQL; configure its connection string in Azure App Service. Product
endpoints use the database provider selected for the current environment.

OpenAPI JSON is available at `/openapi/v1.json`. The API includes `GET
/api/health`, product list/read/create routes, and a Google sign-in flow at
`/api/auth/google/start` (the legacy `/api/auth/google` route remains
available). Product routes require a configured SQL database; product creation requires
a JWT obtained after Google OAuth is configured.

With the local `http` launch profile, open Swagger UI at
`http://localhost:5156/swagger/index.html`; the `https` profile uses
`https://localhost:7064/swagger/index.html`. In Azure, append
`/swagger/index.html` to the App Service URL. The document is at
`/swagger/v1/swagger.json`. Use the **Authorize** button to provide an
administrator JWT for protected operations; the existing `/openapi/v1.json`
endpoint remains available.

Create the first CRM administrator with `POST /api/auth/admin/bootstrap` after
setting `ADMIN_BOOTSTRAP_KEY`. Provide a distinct `username` and `email`, plus
the bootstrap key, name, password, and confirmation. CRM sign-in accepts either
the username or email. An existing administrator can set or change their
username from the signed-in CRM account panel.

## Shiprocket

ShmApi includes the 93 explicit Shiprocket operations from the published
Shiprocket API collection, grouped under
`/api/shiprocket/{category}/{operation}`, as well as a compatibility proxy for
other Shiprocket routes. For example, use
`POST /api/shiprocket/create-update-order/create-custom-order` or
`GET /api/shiprocket/tracking/get-tracking-through-awb/{awb_code}`. All Shiprocket
operations require an administrator JWT, server-side Shiprocket credentials,
and at least one available integration audit database. Audit metadata is
dual-written to Oracle and Azure SQL when both are available; requests proceed
if only one database can record the audit and fail if neither can. Apply the
[Oracle audit schema](./database/Oracle/Schema/integration-api-audit.sql) to the
Oracle account and the
[SQL Server audit schema](./database/SqlServer/Schema/integration-api-audit.sql)
to Azure SQL. Each schema creates `INTEGRATION_API_CALLS` and a one-to-one
`INTEGRATION_API_PAYLOADS` table linked by `API_CALL_ID`; the payload table
stores text request/response bodies for Shiprocket proxy calls. The archive is
not a normalized copy of Shiprocket orders, products, or shipments. JSON fields
containing credentials, tokens, bank-account data, and document attachments are
redacted. Only textual bodies up to 1 MiB are stored; larger, unknown-length, or
binary bodies are marked omitted. Restrict database access and apply a retention
policy appropriate for customer data.

For a safe, idempotent Oracle installation in SQL Developer, run
[`install-shmapi-schema.sql`](./database/Oracle/Schema/install-shmapi-schema.sql).
It creates `Products`, `INTEGRATION_API_CALLS`, and the linked
`INTEGRATION_API_PAYLOADS` table without dropping existing tables or data.
Connect as the target schema user, open the file, and choose **Run Script (F5)**.
For a development schema only, run
[`shmapi-sample-data.sql`](./database/Oracle/Seed/shmapi-sample-data.sql)
after installation to upsert a sample product and a linked synthetic audit
request/response. The fixture uses a reserved negative audit ID and should not
be loaded into production.

For a clean Oracle rebuild of the active ShmApi tables, use
[`rebuild-shmapi-schema.sql`](./database/Oracle/Schema/rebuild-shmapi-schema.sql)
in SQL Developer. It drops and recreates only `Products` and
`INTEGRATION_API_CALLS` plus `INTEGRATION_API_PAYLOADS`; existing data in those
tables is permanently deleted.

The Bruno E2E collection at
[`bruno/ShmApi-E2E`](./bruno/ShmApi-E2E) contains all
100 Shiprocket HTTP operations: the named operations, auth aliases, and
compatibility proxy methods. Open the collection folder in Bruno or Bruno
Connect, select the `Local` environment, set `adminToken` to an administrator
JWT, and replace the `REPLACE_ME` values with account-specific IDs. Mutating
requests include JSON or multipart templates and are blocked unless
`allowLiveShiprocketWrites` is explicitly set to `true` in the environment.
The three CSV upload requests use editable files under `templates/`. Requests
include smoke tests that fail on HTTP 5xx responses; successful Shiprocket
operations still require valid account data and credentials.

ShmApi also includes a native C# Shiprocket MCP server at `/mcp`. It exposes
scoped order, tracking, courier, pickup, and label tools, with OAuth consent,
PKCE, encrypted Shiprocket tokens, and Redis-backed token storage. It is
disabled by default. Set `ShiprocketMcp:Enabled` to `true` to enable it. In
production, also set `OAUTH_ISSUER`, `TOKEN_ENC_KEY`, and `REDIS_HOST`; optional
Redis settings are `REDIS_PORT`, `REDIS_PASSWORD`, and `REDIS_TLS`. The issuer
must be the public HTTPS base URL. For local stdio clients, set
`MCP_TRANSPORT=STDIO`, `SELLER_EMAIL`, and `SELLER_PASSWORD`, then run
`dotnet run --project ShmApi.csproj`. Stdio mode logs only to stderr and grants
the explicitly configured seller's full tool set. The MCP endpoint complements
the administrator-authenticated `/api/shiprocket` HTTP API.

## Configuration

Supply secrets through environment variables, user secrets, or the App Service
configuration. Do not commit credentials.

Legacy `/api/ShmProducts`, auth, checkout, CRM, and support endpoints use the
JSON-backed `IStorageService`, initialized at startup. `DATA_FILE` selects its
file path and defaults to `data.json` in the working directory. That file can
contain customer, order, and payment data; keep it private and backed up. This
storage is separate from the SQL-backed `/api/products` table and the Oracle
sample-data fixture.

For local development, initialize .NET user-secrets and set rotated credentials
there rather than storing them in `appsettings.Development.json`:

```powershell
dotnet user-secrets init --project ShmApi.csproj
dotnet user-secrets set "Authentication:Google:Enabled" "true" --project ShmApi.csproj
dotnet user-secrets set "Authentication:Google:ClientId" "<client-id>" --project ShmApi.csproj
dotnet user-secrets set "Authentication:Google:ClientSecret" "<client-secret>" --project ShmApi.csproj
dotnet user-secrets set "Shiprocket:Email" "<rotated-email>" --project ShmApi.csproj
dotnet user-secrets set "Shiprocket:Password" "<rotated-password>" --project ShmApi.csproj
dotnet user-secrets set "Razorpay:KeyId" "<rotated-key-id>" --project ShmApi.csproj
dotnet user-secrets set "Razorpay:KeySecret" "<rotated-key-secret>" --project ShmApi.csproj
dotnet user-secrets set "Authentication:Jwt:SigningKey" "<new-signing-key>" --project ShmApi.csproj
dotnet user-secrets set "Authentication:AdminEmails:0" "<administrator-email>" --project ShmApi.csproj
dotnet user-secrets set "ADMIN_BOOTSTRAP_KEY" "<new-bootstrap-key>" --project ShmApi.csproj
dotnet user-secrets set "PasswordReset:BaseUrl" "http://localhost:5173" --project ShmApi.csproj
dotnet user-secrets set "PasswordReset:Smtp:Host" "<smtp-host>" --project ShmApi.csproj
dotnet user-secrets set "PasswordReset:Smtp:Port" "587" --project ShmApi.csproj
dotnet user-secrets set "PasswordReset:Smtp:Username" "<smtp-username>" --project ShmApi.csproj
dotnet user-secrets set "PasswordReset:Smtp:Password" "<smtp-password>" --project ShmApi.csproj
dotnet user-secrets set "PasswordReset:Smtp:FromEmail" "<verified-sender-email>" --project ShmApi.csproj
dotnet user-secrets set "Database:Provider" "Oracle" --project ShmApi.csproj
dotnet user-secrets set "Oracle:Password" "<rotated-database-password>" --project ShmApi.csproj
# To use SQL Server instead:
dotnet user-secrets set "Database:Provider" "SqlServer" --project ShmApi.csproj
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<sql-server-connection-string>" --project ShmApi.csproj
```

`appsettings.Development.json` selects Oracle for local development, while
`appsettings.Production.json` selects SQL Server for Azure SQL. The base
`appsettings.json` also selects Oracle. Supply database credentials through
user secrets locally and App Service configuration in production. Set
`Database:Provider` to `Oracle` or `SqlServer` to choose the provider for
`ShmApiDbContext`. Oracle requires host, port, username,
password, and exactly one of service name or SID. SQL Server uses
`ConnectionStrings:DefaultConnection`. Integration audit metadata is written
to both backends using the Oracle settings and SQL Server audit connection
strings. Hangfire continues to use SQL Server. Do not put database passwords
in appsettings files.
ShmApi does not consume the supplied Node, Vite, Resend, or OpenAI settings.

| Purpose | Configuration key |
|---|---|
| Primary EF Core provider | `Database__Provider` (`Oracle` or `SqlServer`) |
| SQL Server database / Hangfire storage | `ConnectionStrings__DefaultConnection` |
| Oracle host / port | `Oracle__Host` / `Oracle__Port` |
| Oracle service name or SID | `Oracle__ServiceName` or `Oracle__Sid` |
| Oracle username / password | `Oracle__Username` / `Oracle__Password` |
| Razorpay audit SQL | `ConnectionStrings__RazorpayDatabase` or `RAZORPAY_SQL_CONNECTION_STRING` |
| Shiprocket audit SQL | `ConnectionStrings__ShiprocketDatabase` or `SHIPROCKET_SQL_CONNECTION_STRING` |
| Redis | `ConnectionStrings__Redis` |
| JWT signing key (minimum 32 bytes) | `Authentication__Jwt__SigningKey` |
| Google OAuth | `Authentication__Google__Enabled`, `Authentication__Google__ClientId`, `Authentication__Google__ClientSecret` |
| Administrator allowlist | `Authentication__AdminEmails__0` (additional entries use `__1`, `__2`, etc.) |
| Password reset links | `PasswordReset__BaseUrl` (public storefront base URL) |
| Password reset SMTP | `PasswordReset__Smtp__Host`, `PasswordReset__Smtp__Port`, `PasswordReset__Smtp__FromEmail`, optional `PasswordReset__Smtp__FromName`, `PasswordReset__Smtp__Username`, `PasswordReset__Smtp__Password`, and `PasswordReset__Smtp__EnableSsl` (defaults to `true`) |
| Azure Blob Storage | `Storage__BlobConnectionString` or `Storage__BlobServiceUri` |
| Blob container | `Storage__ContainerName` |
| Hangfire worker | `Hangfire__Enabled=true` |
| Application Insights | `APPLICATIONINSIGHTS_CONNECTION_STRING` |
| Razorpay API credentials | `RAZORPAY_KEY_ID`, `RAZORPAY_KEY_SECRET` (or `Razorpay__KeyId`, `Razorpay__KeySecret`) |
| Razorpay access token | `RAZORPAY_ACCESS_TOKEN` (optional alternative to API key credentials) |
| Razorpay OAuth credentials | `RAZORPAY_OAUTH_CLIENT_ID`, `RAZORPAY_OAUTH_CLIENT_SECRET` (or `Razorpay__OAuthClientId`, `Razorpay__OAuthClientSecret`) |
| Shiprocket credentials | `SHIPROCKET_EMAIL`, `SHIPROCKET_PASSWORD`, `SHIPROCKET_LOGIN_BEARER_TOKEN` (or `Shiprocket__Email`, `Shiprocket__Password`, `Shiprocket__LoginBearerToken`) |

Google OAuth must be enabled and supplied with a client ID and secret before
startup; the callback URL is `/signin-google`. Add administrator Google account
emails to `Authentication__AdminEmails` to allow access to the Razorpay and
Shiprocket gateways. Razorpay routes are forwarded under `/api/razorpay/{route}`
to the fixed `api.razorpay.com` host; OAuth token and revoke routes use the
fixed `auth.razorpay.com` host. Shiprocket routes are forwarded under
`/api/shiprocket/{route}` after the API obtains and caches a server-side token.
Both gateways accept GET, POST, PUT, PATCH, and DELETE requests and preserve
query strings and response bodies. Razorpay device activity requests require
`X-Razorpay-Device-Mode: wired` or `wireless`. Shiprocket blocked-pincode
requests use its serviceability host, and blocked-pincode uploads are limited
to 1 MiB.

Apply the Oracle and SQL Server audit schema scripts above to the respective
databases. SQL Server auditing falls back from the provider-specific connection
string to `ConnectionStrings:DefaultConnection`. Audit metadata contains the
provider, method, upstream route, status, duration, and error code; query strings
and authorization headers are not archived. The linked payload table stores
bounded request/response text for Shiprocket proxy calls, with sensitive JSON
fields redacted as described above. The notification
contracts are present, but a delivery provider has not been selected and no
notification delivery is registered. Gateway requests continue when one audit
database is available, set `X-Integration-Audit-Warning` on partial writes, and
fail with `503` only if neither audit database can record the request.

EF Core migrations can be added to this project with `dotnet ef migrations add
InitialCreate --project ShmApi.csproj`. Hangfire is disabled by default; enable
it after configuring the Azure SQL connection string.

## Azure App Service deployment

The GitHub Actions workflow at `.github/workflows/azure-webapp.yml` publishes
the API on pushes to `main` or manual dispatch. Configure the repository
secrets `AZURE_WEBAPP_NAME` and `AZURE_WEBAPP_PUBLISH_PROFILE`, then set the
runtime configuration above in the App Service configuration.
