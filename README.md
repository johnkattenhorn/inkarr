# Inkarr

**Request eBooks like you request movies in Seerr.**  
Inkarr helps your household discover and request eBooks, hands them off to Chaptarr (or searches your Prowlarr/Newznab indexers directly), and links them into BookLore, Audiobookshelf, or your eBook library.

> **Inspiration & Credit:** Inkarr is a ground-up .NET 10 + React/TypeScript build inspired by the design, UX, and workflow of **[Spokarr](https://github.com/BlugDeg/Spokarr)** by **[BlugDeg](https://github.com/BlugDeg)**. If you are looking for an audiobook request manager for Audible + Audiobookshelf, go use Spokarr!

---

## Planned Architecture

- **Catalog**: [Hardcover](https://hardcover.app) as primary catalog (trending, series, genres, native `hc:<id>` IDs) with **Open Library** and **Google Books** fallback.
- **Acquisition**: **Chaptarr-first** (`hc:<id>` native lookup with `ebookMonitored: true`), plus direct **Prowlarr / Newznab** search with eBook-specific release scoring (EPUB > AZW3/KEPUB > MOBI > PDF, audio & omnibus rejection) and download client support (qBittorrent, SABnzbd, NZBGet, Transmission, Deluge).
- **Libraries**: Pluggable library adapters starting with **BookLore**, **Audiobookshelf**, and **Local Folder** (with decoupled **local + OIDC SSO** authentication).
- **Deployment**: Single Docker image (ASP.NET Core 10 Minimal API + bundled React 19 TypeScript PWA + SQLite `/data/inkarr.db`).

## Development

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/)
- [Node.js 22+](https://nodejs.org/)

### Run locally

```bash
# Backend (.NET 10 API + Swagger/Scalar at /scalar/v1)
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
