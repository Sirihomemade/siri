# SHFAPI

The Express REST API is deployed as the `api` Firebase Cloud Function in `asia-south1`. Production persistence uses Firestore and Firebase Authentication; the Admin SDK accesses Firestore and Storage. JSON storage is retained for local development and tests. The legacy Oracle adapter remains available for a local transition, while Oracle and MySQL drivers are development dependencies for migration tools.

## Local development and tests

Run both projects from the repository root with `npm run dev`. The API listens on port 3001. Without `DB_DRIVER`, Firebase project settings, or Oracle credentials, it uses the local JSON file. Run `npm test` from this folder to execute the API integration and adapter tests.

For local Firebase development, set `DB_DRIVER=firestore`, `FIREBASE_PROJECT_ID`, and the `VITE_FIREBASE_*` Web app values in the ignored root `.env`. Authenticate Firebase Admin with Application Default Credentials or the Firestore emulator. Never commit service-account credentials.

## Firebase runtime setup

Create the Firestore database and Storage bucket in `asia-south1`, enable Email/Password and Google Authentication, and configure `VITE_FIREBASE_API_KEY`, `VITE_FIREBASE_APP_ID`, `FIREBASE_PROJECT_ID`, `DB_DRIVER=firestore`, and `FIREBASE_STORAGE_BUCKET` in the ignored root `.env`. `firebase.json` deploys the Hosting SPA, API Function, Firestore rules/indexes, and Storage rules. The Firestore rules deny direct client access; the Storage rules allow reads only for product images and deny client writes.

The bootstrap endpoint requires the `ADMIN_BOOTSTRAP_KEY` Functions secret. Optional provider secrets (Razorpay, Shiprocket, Resend, WhatsApp, and OpenAI) must be added to Secret Manager and to the `secrets` list in `server/function.js` before deployment. Redeploy after changing secret bindings. The API fails closed when provider integrations are not configured.

The Function is limited to one instance and one concurrent request because the current API uses a serialized in-memory data snapshot. Firestore collections are loaded at process startup and written as a serialized snapshot. Do not raise those limits without replacing that model with transactional per-entity operations.

## Oracle-to-Firestore migration

Configure a read-only Oracle source account and destination Firebase project in the ignored root `.env`, then run `gcloud auth application-default login`.

```powershell
npm run migrate:oracle-to-firestore
$env:FIRESTORE_MIGRATION_CONFIRM = "siri-daa91"
npm run migrate:oracle-to-firestore -- --apply
```

The first run is a dry run. The apply run refuses a non-empty Firestore database and requires the confirmation value to exactly match `FIREBASE_PROJECT_ID`; it verifies imported counts and does not change Oracle. Inline product images are uploaded to Firebase Storage. Existing scrypt password hashes are intentionally discarded: customers must register again with a verified email, and the first Firebase admin must be bootstrapped separately.

The legacy MySQL-to-Oracle tool remains available as `npm run migrate:mysql-to-oracle`; it reads settings from the root `.env`.

The API endpoint index is available at `/api`, with OpenAPI at `/api/openapi.json`. Payment and shipping integrations require their own provider accounts, secrets, webhook setup, and test-mode validation before live traffic.
