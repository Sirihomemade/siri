# Siri's Home Foods

The repository contains the ShmUi React/Vite storefront and the ShmApi ASP.NET
Core API.

## Run locally

Install Node.js 22+ and the .NET 10 SDK. From the repository root:

```powershell
npm run setup
npm run dev
```

This starts both apps. Open the UI at [http://localhost:5173](http://localhost:5173).
The UI proxies `/api` requests to ShmApi at `http://localhost:5156`; the API
health endpoint is [http://localhost:5156/api/health](http://localhost:5156/api/health).
Press Ctrl+C to stop both processes.

## Configuration

Keep local settings with their app:

- ShmUi Vite settings, such as `VITE_API_PROXY_TARGET`, go in
  `ShmUi/.env.local`. The proxy defaults to `http://localhost:5156`.
- ShmApi settings belong in its `appsettings.Development.json`, ASP.NET Core
  environment variables, or .NET user secrets. Do not put API secrets in
  `VITE_*` variables.

## Root commands

- `npm run dev` starts ShmApi and ShmUi together.
- `npm run build` builds both projects.
- `npm test` runs the ShmApi test suite.
- `npm run start:api` runs only ShmApi.

See [ShmUi/README.md](./ShmUi/README.md) and
[ShmApi/README.md](./ShmApi/README.md) for app-specific details.
