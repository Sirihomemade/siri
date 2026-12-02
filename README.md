# Siri's Home Foods

A responsive storefront and store-operations workspace built with React, TypeScript, Vite, and an Express REST API. Firebase Authentication, Cloud Functions, Firestore, Storage, and Hosting are the production platform; JSON remains available for local development and tests. The legacy Oracle adapter is retained for migration and local transition only, not for the Firebase deployment. On first startup after this catalog update, the old product list is replaced by the sweets and pickle catalog while existing customers and orders are retained.

The reusable brand lockup is available as scalable SVG artwork in `public/siris-home-foods-logo.svg`, with a light-on-dark variant at `public/siris-home-foods-logo-light.svg`. Use the same logo on the storefront, CRM, packaging, product labels, and apparel.

## Run locally

```sh
npm run setup
```

For local development with the JSON-backed API, run `npm run dev`.

Open [http://localhost:5173](http://localhost:5173). If that port is in use, Vite may choose `5174`; both local origins are allowed by the API. The Vite development server proxies `/api` requests to the API at `http://localhost:3001`.
The shared `request` client uses `/api`; Vite proxies it to the local API, and Firebase Hosting rewrites it to the Cloud Function in production. Set `VITE_API_PROXY_TARGET` only when changing the local proxy target.

The endpoint index is available at [http://localhost:3001/api](http://localhost:3001/api), and the complete OpenAPI 3.1 document is at [http://localhost:3001/api/openapi.json](http://localhost:3001/api/openapi.json). The index returns each endpoint's method, access requirement, summary, and full URL.

The storefront also has direct browser routes: `/home`, `/products`, `/products/:category`, `/product/:product-name`, `/story`, `/track-order`, `/account`, `/cart`, and `/checkout`. The CRM routes are `/crm`, `/crm/products`, `/crm/orders`, `/crm/customers`, and `/crm/login`. These page URLs are separate from the JSON API paths under `/api`.

## Firebase deployment

The Firebase target is `siri-daa91`. Production uses Firebase Hosting for the React SPA, one serialized Cloud Function for the Express API, Firestore for records, Firebase Authentication for customer/admin identities, and Firebase Storage for uploaded product images. The API uses the Admin SDK, so Firestore and Storage client rules deny direct client writes.

1. In Firebase Console, enable Email/Password and Google under **Authentication → Sign-in method**. Add the Hosting domains to Authorized domains. Create the Firestore database and a Storage bucket in `asia-south1` before deploying; the database/bucket location cannot be changed later.
2. Register a Firebase **Web app** and add `VITE_FIREBASE_API_KEY` and `VITE_FIREBASE_APP_ID` from that app to the root `.env`. Set `VITE_FIREBASE_PROJECT_ID=siri-daa91` and `VITE_FIREBASE_AUTH_DOMAIN=siri-daa91.firebaseapp.com` there as well. These `VITE_` values are public client settings, not service-account credentials.
3. Use the same root `.env` for API settings, including `DB_DRIVER=firestore`, `FIREBASE_PROJECT_ID=siri-daa91`, and `FIREBASE_STORAGE_BUCKET` set to the bucket name shown in Firebase Console. The root `.env` is ignored by Git; never commit credentials or put secrets in `VITE_` variables.
4. Install and authenticate the Firebase CLI (`npm install --global firebase-tools`, then `firebase login`). Set the required bootstrap secret with `firebase functions:secrets:set ADMIN_BOOTSTRAP_KEY`. Optional payment, shipping, email, WhatsApp, and AI integrations remain disabled until configured with Secret Manager and bound in `shfapi/server/function.js`.
5. From the repository root, run `npm run deploy:firebase`. The deployment builds Hosting, runs API tests, and deploys Hosting, Cloud Functions, Firestore rules/indexes, and Storage rules. Firebase Functions requires a billing-enabled project.
6. Open `/crm/login`, enter the admin email/password and bootstrap key once. After the first administrator is created, rotate `ADMIN_BOOTSTRAP_KEY` to a new random value (the Function still references this secret). The admin receives Firebase Auth's `admin` custom claim; never grant that claim from an email address alone.

Cloud Function concurrency and instance count are limited to one because the existing API operates on a serialized in-memory data snapshot. This preserves current write semantics while moving persistence to Firestore; scale-out/transactional repository refactoring is a separate follow-up.

### CRM login credentials

Customer and administrator credentials are managed by Firebase Authentication. Firestore stores customer profiles, order records, products, payments, and support data, but never stores password hashes. The first Firebase administrator is created through `/api/auth/admin/bootstrap` with `bootstrapKey`, `email`, `name`, and a 12-128 character password; the bootstrap key must be stored as a Functions secret and rotated after setup.

Run the API integration checks with `npm test`.

## Oracle-to-Firestore migration

Oracle access is not performed automatically. The importer requires an authorized Oracle connection and Firebase Application Default Credentials; configure the Oracle connection variables in the ignored root `.env`. Migrate before the API's first request seeds Firestore; the importer intentionally refuses to merge into a non-empty database. It also requires `--apply` and `FIRESTORE_MIGRATION_CONFIRM` to exactly match `FIREBASE_PROJECT_ID`.

Add `ORACLE_USER`, `ORACLE_PASSWORD`, and either `ORACLE_CONNECT_STRING` or `ORACLE_HOST`, `ORACLE_PORT`, and `ORACLE_SERVICE_NAME` to the root `.env`. Run `gcloud auth application-default login`, then a read-only count/dry run with `Set-Location shfapi; npm run migrate:oracle-to-firestore`. After verifying the destination project, set `$env:FIRESTORE_MIGRATION_CONFIRM='siri-daa91'` and run `npm run migrate:oracle-to-firestore -- --apply`. The script verifies collection counts and migrates inline product images to Firebase Storage. Back up Oracle and Firebase first; this does not delete or modify the Oracle source.

Firebase Auth cannot import the application's existing scrypt hashes. Customer profiles and order history migrate, but customers must create Firebase Auth credentials with their existing email (verified email is required to link their old profile). Legacy admin hashes are not transferred; create the Firebase administrator through the one-time bootstrap flow. Do not reuse the Oracle password hashes as Firebase credentials.

### One-time migration from MySQL

The application no longer uses MySQL at runtime. To preserve records from an existing MySQL deployment, stop the app and add the old MySQL connection settings (`MIGRATION_MYSQL_HOST`, `MIGRATION_MYSQL_USER`, `MIGRATION_MYSQL_PASSWORD`, and `MIGRATION_MYSQL_DATABASE`) to the root `.env`, along with the destination Oracle connection settings. Use a dedicated Oracle schema account. Run `Set-Location shfapi; npm run migrate:mysql-to-oracle`; the script reads the seven legacy tables, creates the Oracle schema, refuses to overwrite a non-empty Oracle schema, and verifies imported record counts. Remove the migration-only variables from `.env` after the migration. The old MySQL service remains unchanged.

## Payments and shipping

The storefront checkout collects a recipient's first and last name, email, phone, street address, optional second address line and landmark, city, state/region, country, and postal code. Prices are recalculated from the server catalog. The API creates Razorpay orders, and only a captured payment with a valid HMAC signature can create a paid order. Stock is checked again after capture; if stock changed while payment was in progress, the API requests a refund instead of confirming an unavailable order.

1. Create Razorpay **test-mode** API keys in the Razorpay dashboard. Store `RAZORPAY_KEY_ID`, `RAZORPAY_KEY_SECRET`, and `RAZORPAY_WEBHOOK_SECRET` in Firebase Secret Manager and bind the secret names in `shfapi/server/function.js` before deploying. Never put a secret in a `VITE_*` variable or browser code.
2. Configure a Razorpay webhook at `https://siri-daa91.web.app/api/payments/razorpay/webhook`, subscribe to `payment.captured` and `payment.failed`, and store its signing secret as `RAZORPAY_WEBHOOK_SECRET`. The endpoint verifies the signature against the exact raw request body and confirms payment status with Razorpay before recording the event.
3. Store `SHIPROCKET_EMAIL` and `SHIPROCKET_PASSWORD` as Firebase secrets and bind them in `shfapi/server/function.js`. These are used only by the server to obtain a Shiprocket token. Configure pickup location, channel ID, and package dimensions as non-secret Function environment values.
4. In the CRM Orders page, choose **Create shipment** for a paid order with shipping details. This creates the Shiprocket order; courier/AWB booking may still need to be completed in Shiprocket. Any returned HTTPS tracking link is shown to the customer in order tracking.
5. Redeploy the Function after changing secret bindings. Provider integrations return a configuration error until credentials are set; checkout never falls back to an unpaid order.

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
- CRM access, catalog writes, and customer/order management require a Firebase Auth ID token; admin access is based on a server-assigned Firebase custom claim. Customer signup and Google sign-in use Firebase Authentication.
- Firebase Auth owns passwords and sessions. Firestore stores profile/order data without password hashes. The API applies request-size limits, login/payment rate limits, exact-origin CORS checks, and security headers.

## Google sign-in setup

Enable the Google provider under Firebase Console → Authentication → Sign-in method and add the Firebase Hosting domain to Authorized domains. The UI uses Firebase's Google popup flow; no Google OAuth client secret is exposed to the API or browser source.

## REST endpoints

| Method | Endpoint | Purpose |
| --- | --- | --- |
| GET | `/api` | Discover the API endpoints |
| GET | `/api/health` | API health and active storage driver |
| GET, POST | `/api/products` | List or create products |
| GET | `/api/products/:id` | Fetch one product |
| PUT, PATCH, DELETE | `/api/products/:id` | Update or remove a product (administrator) |
| POST | `/api/auth/register` | Save a Firebase-authenticated customer profile |
| POST | `/api/auth/login` | Legacy local JSON-mode sign-in; production uses Firebase Auth |
| GET | `/api/auth/me` | Inspect or create the Firebase-authenticated profile |
| POST | `/api/auth/logout` | Legacy local JSON-mode sign-out; production uses Firebase Auth |
| POST | `/api/auth/admin/bootstrap` | Create the first Firebase admin (bootstrap secret required) |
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
    api-client.ts  API request helper with Firebase ID tokens
    firebase.ts    Firebase Authentication client configuration
    main.tsx       React entry point
    styles.css     Responsive design system and motion
  public/          Static brand assets
  vite.config.ts   Vite build and local API proxy
  package.json     UI-only dependencies and scripts
shfapi/
  server/
    index.js       REST routes, validation, authentication, and persistence
    function.js    Firebase Cloud Functions HTTP entry point
    firestore-storage.js Firestore persistence
    firebase-media.js Product image upload handling
    oracle-storage.js Oracle migration source reader
    data.json      Created at runtime; do not commit customer/order data
  tests/           API integration tests and provider mocks
  scripts/         Oracle-to-Firestore and legacy database migration utilities
  package.json     API-only dependencies and scripts
```

The root `package.json` orchestrates setup, local development, build, tests, and Firebase deployment. Run `npm run setup` once, then `npm run dev`.

Payment and Shiprocket integrations require provider credentials and operational setup. Before accepting live orders, configure provider secrets, backups, monitoring, and verified Razorpay webhooks/refund handling. Test every payment and fulfillment state in provider sandboxes first.
