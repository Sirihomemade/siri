# ShmApi Shiprocket E2E collection

Open this folder as a collection in Bruno or Bruno Connect, then select the
`Local` environment from the collection's `environments` folder. It provides
the local API URL, admin JWT placeholder, and manual-auth test variables. The
Shiprocket and Razorpay subcollections keep their own `Local` environments.

Before running requests:

1. Start ShmApi and set `baseUrl` and `adminToken` for the local API folders.
2. For Shiprocket direct requests, set the API-user credentials and
   `shiprocketToken` in the private `Local` environment. Those requests use
   fixed full Shiprocket URLs and bypass ShmApi.
3. Replace placeholder path and query variables with valid account data.

Mutating operations stop in a pre-request script unless
`allowDirectShiprocketWrites` is set to `true`. These operations affect the
configured Shiprocket account. The included test on each request is a smoke
check for HTTP 5xx responses; it does not assert provider-specific business
success.

The `Shiprocket` folder contains 101 direct requests across 22 categories,
including query parameters, bearer authorization, JSON examples, and CSV
templates. These call Shiprocket directly using fixed full URLs and
`shiprocketToken`. Generate a Shiprocket token
with `Authentication API / Generate Token`, then copy its `token` value into
`shiprocketToken` for the other direct requests. Enter Shiprocket API-user
credentials only in a private local environment and never commit or share
them. Direct requests bypass ShmApi's proxy and audit logging.

The local ShmApi proxy is already implemented and obtains its Shiprocket token
server-side from `SHIPROCKET_EMAIL` and `SHIPROCKET_PASSWORD`; no additional
controller code was needed for the documented routes.

Direct Shiprocket POST/PATCH/PUT/DELETE calls are blocked unless
`allowDirectShiprocketWrites` is set to `true`. Shiprocket documents that valid
requests can affect live account data; review each request before enabling
writes.

The `Manual Auth`, `CRM`, and `Razorpay` folders contain requests for the
application's manual signup/login, CRM pricing and reporting, Razorpay gateway,
and payment endpoints. Manual auth uses `userToken` from the legacy login
response; copy the returned `token` into `userToken` to call `/me` or logout.
This is an opaque legacy session token, not an administrator JWT. CRM and
admin-only Razorpay requests use `adminToken`; replace the placeholder with an
administrator JWT before sending them.

Signup, CRM pricing changes, Razorpay proxy mutations, and payment operations
are disabled by default. Review the target and request first, then set the
matching environment switch (`allowManualAccountCreation`, `allowCrmWrites`, or
`allowRazorpayWrites`) to `true` when you intentionally want to send one. The
proxy requests use `razorpayRoute`; change it to a route/method supported by
Razorpay. Payment verification and failure requests require real values from a
completed Razorpay checkout. Do not enable write switches against production
unless you intend real account, pricing, or payment changes. No password-reset
endpoint exists in the API yet.
