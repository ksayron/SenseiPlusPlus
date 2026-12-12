# Sensei++ public site

A standalone React/Vite landing page. It requires no account, backend, telemetry, GitLab credentials, or model connection. The three-stage Work example is fictional and does not read a repository or send data.

## Run locally

From the repository root, with Node 24 and npm 11:

```powershell
npm --prefix public ci
./scripts/Start-Local.ps1 -Service Public
```

The landing page runs at http://127.0.0.1:5176. It can run alongside Client and Backend; neither needs to be started to read the landing page or use its example. Work and Personal links use the usual HTTPS client at localhost:5173. The landing server binds only to the loopback interface by default. To run the built page locally, add `-Offline` to the launcher.

## Deploy as static files

1. Set `VITE_SENSEI_APP_URL` at build time to the deployed web client's origin (e.g. `https://app.example.com`). If unset, the production links use same-origin `/work` and `/learn`; ensure those are routed to the signed-in client, not to this SPA.
2. Run `npm --prefix public ci` and `npm --prefix public run build`.
3. Serve `public/dist/` through a static host or Nginx. A separate hostname for the landing page with an explicit app URL gives the clearest boundary. Only `public/dist/` ships.

The site has English and Russian copy. It stores only the chosen language, and the interactive example is reset on reload. The shadcn/ui wrappers are sourced from the main Sensei++ client, use Base UI primitives, and carry their license notices under `public/licenses/`.

## Visual direction

The landing page extends the professional Graphite identity rather than the legacy learning client. It compares a dark split product preview, a light centered editorial hero, and a documentation-style index. The first shows the Work example above the fold on desktop while keeping the Personal section distinct. Use the dark/light sections and clear cards from the supplied references as composition cues, not as copied artwork.

Verified the production bundle at 1440, 768, 390 and 320 pixels in Chromium, including keyboard navigation of the example, the FAQ, both languages and layout overflow. The public page makes no external runtime requests.
