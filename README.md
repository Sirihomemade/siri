# Siri's Home Foods

A responsive storefront and store-operations workspace built with React, TypeScript, Vite, and an Express REST API. Oracle can be selected as the primary persistent store; JSON remains available for local development and tests. On first startup after this catalog update, the old product list is replaced by the sweets and pickle catalog while existing customers and orders are retained.

The reusable brand lockup is available as scalable SVG artwork in `public/siris-home-foods-logo.svg`, with a light-on-dark variant at `public/siris-home-foods-logo-light.svg`. Use the same logo on the storefront, CRM, packaging, product labels, and apparel.

## Run locally

```sh
npm run setup
```

For local development, copy the safe template and fill in local settings:

```powershell
Copy-Item .env.example .env
npm run dev
```

Open [http://localhost:5173](http://localhost:5173). If that port is in use, Vite may choose `5174`; both local origins are allowed by the API. The Vite development server proxies `/api` requests to the API at `http://localhost:3001`.
The UI and API now build and deploy separately. The shared `request` client uses `/api` locally; set `VITE_API_BASE_URL` to the deployed API base ending in `/api` when the UI and API have different origins. Set `VITE_API_PROXY_TARGET` to change the local Vite proxy target. The API's public URL for discovery and OpenAPI is `API_PUBLIC_URL`.

The endpoint index is available at [http://localhost:3001/api](http://localhost:3001/api), and the complete OpenAPI 3.1 document is at [http://localhost:3001/api/openapi.json](http://localhost:3001/api/openapi.json). The index returns each endpoint's method, access requirement, summary, and full URL.

The storefront also has direct browser routes: `/home`, `/products`, `/products/:category`, `/product/:product-name`, `/story`, `/track-order`, `/account`, `/cart`, and `/checkout`. The CRM routes are `/crm`, `/crm/products`, `/crm/orders`, `/crm/customers`, and `/crm/login`. These page URLs are separate from the JSON API paths under `/api`.

For local Oracle development, copy `.env.example` to the ignored root `.env` file and set `DB_DRIVER=oracle`. The local root environment is loaded by the API and Vite; project-specific templates are also available in `shfapi/` and `shfui/`. Provide Oracle and admin credentials through runtime environment variables or a secret manager; `.env` is ignored and should remain local-only. Use a dedicated application schema account with only the required object privileges; do not use `SYS`/`SYSDBA` for the application. Set `DB_DRIVER=json` to use JSON storage instead.

For pre-production, deploy `shfui` and `shfapi` as separate services from the same repository, setting each service's root directory to its own folder. In `shfui`, run `npm ci && npm run build`, publish `dist/`, and set `VITE_API_BASE_URL` to the API's HTTPS URL ending in `/api`. In `shfapi`, run `npm ci` and start with `npm run start:prod`; configure `APP_ORIGINS` to include the UI origin and set `API_PUBLIC_URL` to the API's HTTPS URL ending in `/api`. Provide all credentials through the platform's environment/secrets settings, use a separate pre-production Oracle schema, and use provider test credentials. The API no longer serves the UI build. Use HTTPS and a unique CRM password of at least 12 characters.

### CRM login credentials

CRM username/password accounts are stored in the `siri_admin_users` table with an ID, username, salted `password_hash`, and creation time. To create the first administrator, set `ADMIN_BOOTSTRAP_KEY` in the API runtime environment, then send `POST /api/auth/admin/bootstrap` with `bootstrapKey`, `username`, `password`, and `confirmPassword`. The password must be 12-128 characters. Bootstrap works only while the table is empty; unset `ADMIN_BOOTSTRAP_KEY` after creating the account. Sign in through the existing `/api/auth/login` endpoint with that username and password. Never store or send plaintext passwords to the API database.

Run the API integration checks with `npm test`.

## Oracle storage

1. Create an Oracle service and a dedicated schema user with privileges to create and modify the application's tables. Do not use the `SYS` account for application data.

2. Set `DB_DRIVER=oracle`, `ORACLE_HOST`, `ORACLE_PORT`, `ORACLE_SERVICE_NAME`, `ORACLE_USER`, and `ORACLE_PASSWORD` as runtime environment variables or secret-manager values. `ORACLE_CONNECT_STRING` can be used instead of the host, port, and service name. Keep database credentials out of source control.
3. Restart the API. It creates the required tables automatically. If those tables are empty, it imports the current `shfapi/server/data.json` (or the seed catalog) once; the JSON file is retained as a backup. When Oracle is configured, Oracle is the source of truth. Without Oracle settings, the app continues to use JSON.
4. `ORACLE_PRIVILEGE=SYSDBA` is supported only with Oracle Client libraries (Thick mode) and is strongly discouraged for the app. Set `ORACLE_CLIENT_LIB_DIR` if the client libraries are not discoverable through `PATH`. Use an ordinary application schema account instead.

### One-time migration from MySQL

The application no longer uses MySQL at runtime. To preserve records from an existing MySQL deployment, stop the app, copy `shfapi/.env.migration.example` to the ignored root `.env.migration` file, and enter the old MySQL and destination Oracle connection settings there. Use a dedicated Oracle schema account. Run `Set-Location shfapi; npm run migrate:mysql-to-oracle`; the script reads the seven legacy tables, creates the Oracle schema, refuses to overwrite a non-empty Oracle schema, and verifies imported record counts. Keep a database backup and remove `.env.migration` after the migration. The old MySQL service remains unchanged.

## Payments and shipping

The storefront checkout collects a recipient's first and last name, email, phone, street address, optional second address line and landmark, city, state/region, country, and postal code. Prices are recalculated from the server catalog. The API creates Razorpay orders, and only a captured payment with a valid HMAC signature can create a paid order. Stock is checked again after capture; if stock changed while payment was in progress, the API requests a refund instead of confirming an unavailable order.

1. Create Razorpay **test-mode** API keys in the Razorpay dashboard and set `RAZORPAY_KEY_ID` and `RAZORPAY_KEY_SECRET` in the ignored `.env` file. Never put the secret in a `VITE_*` variable or browser code. Use live credentials only after completing Razorpay onboarding and testing the production deployment.
2. Configure a Razorpay webhook at `https://your-api.example/api/payments/razorpay/webhook`, subscribe to `payment.captured` and `payment.failed`, and store its signing secret as `RAZORPAY_WEBHOOK_SECRET`. The endpoint verifies the signature against the exact raw request body and confirms payment status with Razorpay before recording the event.
3. Set `SHIPROCKET_EMAIL` and `SHIPROCKET_PASSWORD` in the API environment. These are used only by the server to obtain a Shiprocket token. Optionally set the pickup location, channel ID, and package dimensions from `shfapi/.env.example`.
4. In the CRM Orders page, choose **Create shipment** for a paid order with shipping details. This creates the Shiprocket order; courier/AWB booking may still need to be completed in Shiprocket. Any returned HTTPS tracking link is shown to the customer in order tracking.
5. Restart the API after changing environment variables. Provider integrations return a configuration error until credentials are set; checkout never falls back to an unpaid order.

Credentials pasted into chat, screenshots, source code, or a Vite variable should be treated as exposed: rotate them in the provider dashboards before use. Only the Razorpay public key ID is sent to the browser. Razorpay secret and Shiprocket credentials remain server-side.

## Customer and store features

- Browse and filter sweets, vegetarian pickles, and non-vegetarian pickles. Products are sold in 250g and 500g packs with selectable quantities.
- Prices are displayed in INR. New catalog items start at ₹100 for 250g and ₹200 for 500g; administrators can edit both prices in the CRM.
- Manage a local shopping bag, see pack sizes and prices, and complete server-priced Razorpay checkout. Product images fly to the bag; favorites are saved in the browser.
- Create an account with first and last name, email, phone number, password, and password confirmation; enter full delivery details at checkout.
- Track order fulfillment states and see item-by-item progress.
- Create Shiprocket shipments from paid orders in the admin Orders page and share available courier tracking links.
- Manage catalog entries in the admin-only CRM, including 250g/500g INR prices, comparison price, pack inventory, category, description, badge, and image URL or local image upload.
- Review order totals and update fulfillment states; view customers, order counts, and lifetime spend.
- CRM access, catalog writes, and customer/order management require a signed-in administrator. CRM username/password accounts are stored in the `siri_admin_users` database table; the first account is created through the one-time API bootstrap route. Customer signup remains available from the storefront. The legacy `ADMIN_EMAIL` plus `ADMIN_SETUP_KEY` flow and verified Google admin sign-in remain available.
- Customer passwords are stored as salted scrypt hashes. Bearer sessions expire after eight hours and are held in memory, so API restarts sign everyone out. The API applies request-size limits, login/payment rate limits, exact-origin CORS checks, and security headers. Use a durable session store and secure, HTTP-only cookies before production deployment.

## Google sign-in setup

Manual email/password signup works without provider setup. To enable Google OAuth:

1. Create a Google OAuth 2.0 Web application client in Google Cloud Console.
2. Add `http://localhost:3001/api/auth/google/callback` as an authorized redirect URI for local development.
3. Copy `.env.example` to `.env` and set `GOOGLE_CLIENT_ID`, `GOOGLE_CLIENT_SECRET`, and `ADMIN_EMAIL`. Set `GOOGLE_REDIRECT_URI` to the exact API callback URI registered with Google, `APP_ORIGIN` to the primary UI origin, and `APP_ORIGINS` to the allowed UI origins.
4. Restart the API. In production, use HTTPS and a same-origin API or configure an appropriate reverse proxy for `/api`.

The OAuth callback validates Google's signed identity through Google's token-info endpoint, checks the audience, issuer, expiration, and verified email, and exchanges a short-lived one-time code for the application session. Never commit OAuth credentials or `.env`.

## REST endpoints

| Method | Endpoint | Purpose |
| --- | --- | --- |
| GET | `/api` | Discover the API endpoints |
| GET | `/api/health` | API health and active storage driver |
| GET, POST | `/api/products` | List or create products |
| GET | `/api/products/:id` | Fetch one product |
| PUT, PATCH, DELETE | `/api/products/:id` | Update or remove a product (administrator) |
| POST | `/api/auth/register` | Create an email/password customer account |
| POST | `/api/auth/login` | Sign in with email/password |
| GET | `/api/auth/me` | Inspect the current session |
| POST | `/api/auth/logout` | End the current session |
| GET | `/api/auth/google/config` | Check whether Google sign-in is configured |
| GET | `/api/auth/google`, `/api/auth/google/callback` | Start or complete Google OAuth |
| POST | `/api/auth/google/exchange` | Redeem a one-time OAuth login code |
| GET, POST | `/api/customers` | List profiles or create a customer (administrator) |
| GET, PUT, PATCH | `/api/customers/:id` | Read or update an own profile, or any profile as administrator |
| DELETE | `/api/customers/:id` | Remove a customer (administrator; administrator accounts are protected) |
| GET | `/api/orders` | List admin orders or track orders |
| POST | `/api/orders` | Legacy direct order route (automated tests only; disabled otherwise) |
| POST | `/api/payments/razorpay/orders` | Create a server-priced Razorpay checkout order |
| POST | `/api/payments/razorpay/verify` | Verify captured payment and create the order |
| POST | `/api/payments/razorpay/failure` | Record a Razorpay-verified failed payment attempt |
| POST | `/api/payments/razorpay/webhook` | Verify signed Razorpay payment events |
| GET | `/api/crm/payment-overview` | Admin-only payment counts and recent payment sessions |
| GET | `/api/orders/:id` | Fetch an order (administrator, owner, or guest with confirmation email) |
| PUT, PATCH | `/api/orders/:id` | Update shipping address or fulfillment status (administrator) |
| DELETE | `/api/orders/:id` | Cancel an unshipped order and restore stock (administrator; order history is retained) |
| POST | `/api/orders/:id/shiprocket` | Create a Shiprocket shipment (administrator) |

Direct `POST /api/orders` is retained only for automated tests and returns `410 Gone` in other environments; storefront orders must use the verified Razorpay flow.

## Project layout

```text
shfui/
  src/
    App.tsx        Storefront, account, checkout, and CRM UI
    api-client.ts  Shared API URL and request helper
    main.tsx       React entry point
    styles.css     Responsive design system and motion
  public/          Static brand assets
  vite.config.ts   Vite build and local API proxy
  package.json     UI-only dependencies and scripts
shfapi/
  server/
    index.js       REST routes, validation, authentication, and persistence
    oracle-storage.js Oracle schema, import, and persistence adapter
    data.json      Created at runtime; do not commit customer/order data
  tests/           API integration tests and provider mocks
  scripts/         One-time database migration utilities
  package.json     API-only dependencies and scripts
```

The root `package.json` only orchestrates setup, local development, build, and tests. Run `npm run setup` once, then `npm run dev`; for deployment, configure each project independently.

Payment and Shiprocket integrations require provider credentials and operational setup. Before accepting live orders, configure HTTPS, a dedicated least-privilege database account, durable sessions, backups, monitoring, and verified Razorpay webhooks/refund handling. Test every payment and fulfillment state in the provider sandboxes first.
