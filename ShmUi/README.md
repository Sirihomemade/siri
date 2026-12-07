# ShmUi

The React and Vite storefront/CRM project. It calls ShmApi through the shared client in `src/api-client.ts`.

## Local development

Run from the repository root:

```powershell
npm run setup
npm run dev
```

Vite listens on port 5173 and proxies `/api` to the API configured by `VITE_API_PROXY_TARGET`. The default is `http://localhost:5156`.

## Build and deploy

```powershell
Set-Location ShmUi
$env:VITE_API_BASE_URL = "https://your-api.example/api"
npm install
npm run build
```

Deploy the generated `dist/` folder to a static web host. Configure `VITE_API_BASE_URL` at build time and add the UI's HTTPS origin to ShmApi's `APP_ORIGINS`. `VITE_PUBLIC_SUPPORT_EMAIL` and `VITE_PUBLIC_WHATSAPP_NUMBER` are public storefront values; never place API credentials in `VITE_*` variables.
