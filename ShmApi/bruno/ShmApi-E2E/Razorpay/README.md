# Razorpay API collection

Select the `Local` environment before sending requests. `baseUrl` points to the local ShmApi server, and `adminToken` is used by the Razorpay proxy and OAuth management requests.

- Configure Razorpay API and OAuth credentials in the ShmApi server environment; the collection does not contain secret keys.
- Payment checkout endpoints use the app's normal customer flow and do not send a bearer token. Proxy and OAuth management requests use the administrator bearer token.
- Update payment IDs and OAuth values in `Local.bru` before running the corresponding requests.
- Payment mutations and proxy writes are disabled by default. Set `allowRazorpayWrites` to `true` only when you intend to send them.

The collection organizes its 9 requests into Payments, OAuth, and API Proxy folders.
