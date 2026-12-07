# Shiprocket API collection

Select the `Local` environment before sending requests. It defines the Shiprocket API-user credentials, bearer token, endpoint parameters, and test IDs. Requests use fixed full Shiprocket URLs.

- `POST Authentication API/auth/login` obtains a Shiprocket bearer token. Copy the returned token into `shiprocketToken`; Shiprocket tokens expire after 10 days.
- The regular API uses `https://apiv2.shiprocket.in/v1/external`. Blocked-pincode requests use `https://serviceability.shiprocket.in/v1/external`.
- All requests except token generation use the bearer token. Update ID and account-specific variables in `Local.bru` before running requests.
- Requests that create, update, cancel, import, or otherwise write live Shiprocket data are disabled by default. Set `allowDirectShiprocketWrites` to `true` only when you intend to send those requests to your account.
- CSV imports use the sample files in `templates`.

The collection contains 101 requests organized into 22 Shiprocket API categories. Request file names identify the HTTP method and endpoint path. Hyperlocal and International tracking requests are nested within their respective category folders.
