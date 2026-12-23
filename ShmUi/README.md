# ShmUi

The React and Vite storefront/CRM project. It calls ShmApi through the shared client in `src/api-client.ts`.

## Local development

Run from the repository root:

```powershell
npm run setup
npm run dev
```

Vite listens on port 5173 and proxies `/api` to the API configured by `VITE_API_PROXY_TARGET`. The default is `http://localhost:5156`.

## SEO and analytics

The public assets include `robots.txt`, `sitemap.xml`, and the Google Search
Console HTML verification file `googled3867cc10979f07c.html`. Deploy the site,
confirm `https://sirihomemade.com/googled3867cc10979f07c.html` is reachable,
then click **Verify** in Search Console. Submit the sitemap after confirming
its URL entries use the `sirihomemade.com` domain. Storefront pages set
page-specific titles, descriptions, canonical URLs, social sharing metadata,
and Organization/Website structured data. Indexing and search appearance are
controlled by search engines; use Search Console's URL Inspection tool to
request a crawl after verification.

Microsoft Clarity uses the Siri Home Mades project ID in the Azure deployment.
You can override it with the GitHub Actions repository variable
`VITE_CLARITY_PROJECT_ID`. For a local production build, set the same variable
in `ShmUi/.env.production`. The project ID is public configuration, not a
secret.

## Build and deploy

```powershell
Set-Location ShmUi
$env:VITE_API_BASE_URL = "https://your-api.example/api"
$env:VITE_CLARITY_PROJECT_ID = "your-clarity-project-id"
npm install
npm run build
```

Deploy the generated `dist/` folder to a static web host. Configure `VITE_API_BASE_URL` at build time and add the UI's HTTPS origin to ShmApi's `APP_ORIGINS`. `VITE_PUBLIC_SUPPORT_EMAIL` and `VITE_PUBLIC_WHATSAPP_NUMBER` are public storefront values; never place API credentials in `VITE_*` variables.
