# SHFAPI

The Express REST API, Oracle storage adapter, API integration tests, and database migration utility.

## Local development

Run both projects from the repository root with `npm run dev`. The API listens on port 3001. Its local configuration can be loaded from the repository `.env` or `shfapi/.env`.

## Build, test, and deploy

```powershell
Set-Location shfapi
npm ci
npm test
npm run start:prod
```

Use Node.js 22 or newer. Configure the API's secrets through the host environment, including Oracle connection settings, provider keys, `API_PUBLIC_URL`, `APP_ORIGIN`, and `APP_ORIGINS`. Set `APP_ORIGINS` to the exact UI origin(s). The API serves JSON endpoints only; deploy SHFUI separately. Use a separate database schema and test-mode provider keys for pre-production.

The API endpoint index is available at `/api`, with OpenAPI at `/api/openapi.json`. The one-time MySQL-to-Oracle importer is available as `npm run migrate:mysql-to-oracle`.

## Automatic payment, shipping, and notifications

Razorpay payment verification checks the provider's captured payment before placing an order. A successful order automatically creates the order in the connected Shiprocket account, assigns an AWB, and requests courier pickup. Shiprocket webhooks append timestamped carrier locations and scans to the order history; customers can also refresh live scans from the tracking page using an order number or AWB and their checkout email.

Configure `SHIPROCKET_EMAIL` and `SHIPROCKET_PASSWORD` with credentials for a Shiprocket API user (created under Settings → API), plus `SHIPROCKET_WEBHOOK_SECRET`. The API user needs order-creation, AWB, pickup, and buyer-details access. Set `SHIPROCKET_PICKUP_LOCATION` to the exact pickup-location name in the Shiprocket dashboard (it defaults to `Primary`). In Shiprocket, register `https://<API_PUBLIC_URL>/orders/carrier-webhook` under Settings → API → Webhooks, enable it, and set the security token to the same secret. Shiprocket rejects callback URLs containing words such as `shiprocket`, so use the `/orders/carrier-webhook` path exactly. The API validates the `x-api-key` header and saves each scan's carrier status, location, and timestamp. Live tracking refresh uses Shiprocket's `GET /courier/track/awb/{awb_code}` API and requires an AWB to have been assigned.

For automatic WhatsApp messages, configure `WHATSAPP_ACCESS_TOKEN`, `WHATSAPP_PHONE_NUMBER_ID`, `WHATSAPP_API_VERSION`, `WHATSAPP_ORDER_TEMPLATE`, `WHATSAPP_STATUS_TEMPLATE`, and `ADMIN_WHATSAPP_NUMBER`. The order template must be an approved WhatsApp Cloud API template with six body parameters in this order: order number, customer, items, total, status, tracking details. The status template must have four: order number, status, latest location, tracking details. Customer messages go to the checkout phone number. Only message customers who have opted in to WhatsApp notifications. `WHATSAPP_LANGUAGE_CODE` defaults to `en_US`. Email notifications continue to use Resend when configured.

The storefront records searches only when they match one or more catalog products. Search analytics retain a one-way hash of a random browser ID (not an account identity), matched product names, and aggregate counts for the last 30 days. The CRM Overview displays searches and approximate unique-browser counts; unmatched free-text queries are not stored.
