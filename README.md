# Inkarr

**Request eBooks like you request movies in Seerr.**  
Inkarr helps your household discover and request eBooks, hands them off to Chaptarr (or searches your Prowlarr/Newznab indexers directly), and links them into BookLore, Audiobookshelf, or your eBook library.

> **Inspiration & Credit:** Inkarr is a ground-up .NET 10 + React/TypeScript build inspired by the design, UX, and workflow of **[Spokarr](https://github.com/BlugDeg/Spokarr)** by **[BlugDeg](https://github.com/BlugDeg)**. If you are looking for an audiobook request manager for Audible + Audiobookshelf, go use Spokarr!

---

## Features & Architecture

- **Catalog & Discovery**: [Hardcover](https://hardcover.app) as primary catalog (trending, new releases, series, genres, native `hc:<id>` IDs) with **Open Library** and **Google Books** fallback.
- **Acquisition**: **Chaptarr-first** (`hc:<id>` native lookup with `ebookMonitored: true, audiobookMonitored: false`), plus direct **Prowlarr / Newznab** search (`7020`/`7000`) with eBook-specific release scoring (`EPUB > KEPUB/AZW3 > MOBI > PDF`, audio & omnibus rejection), manual **View releases → Grab** picker, manual requests, and 5 download clients (**SABnzbd**, **qBittorrent**, **NZBGet**, **Transmission**, **Deluge**) with safe `Author/Title/Title.ext` library import.
- **Libraries & Auth**: Pluggable library adapters (**BookLore**, **Audiobookshelf**, **Local Folder**) with decoupled **local accounts**, **invite links**, RBAC permissions, and **OIDC SSO** (PKCE + JWKS).
- **Set & Forget**: Follow authors and series for automatic new-release requests, sync **Hardcover Want-to-Read** or import **Goodreads CSV** exports, **Discord** & **ntfy** alerts, and a secret-redacted **Application Log Viewer**.
- **Deployment**: Single multi-arch Docker image (`linux/amd64`, `linux/arm64` via GHCR) bundling ASP.NET Core 10 Minimal API + React 19 TypeScript PWA + SQLite WAL (`/data/inkarr.db`), plus an Unraid template in [deploy/unraid/inkarr.xml](deploy/unraid/inkarr.xml).

## Development

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/)
- [Node.js 22+](https://nodejs.org/)

### Run locally (.NET Aspire)

```bash
# One-command dev: starts Inkarr.Api, the Vite React 19 UI, and the Aspire Dashboard
dotnet run --project src/Inkarr.AppHost
```

Or run the API and Vite separately:

```bash
# Backend (.NET 10 API + Scalar docs at /scalar/v1)
dotnet run --project src/Inkarr.Api

# Frontend (React 19 + Vite dev server, proxies /api to backend)
cd web
npm ci
npm run dev
```

### Run checks & tests

```bash
# Backend build, format check, and TUnit tests
dotnet build --no-incremental
dotnet test

# Frontend typecheck, lint, format, and Vitest
cd web
npm run check
npm test
```

### Docker

```bash
docker compose up -d
```

Open `http://localhost:5058`.

## Legal

Inkarr is a search and request automation tool. It does not host, index, or provide any copyrighted content. You are responsible for complying with the laws of your jurisdiction and the terms of the services you connect.

## License

[MIT](LICENSE)
