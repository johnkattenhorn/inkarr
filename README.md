<p align="center">
  <img src="web/public/logo.svg" width="96" alt="Inkarr logo">
</p>

<h1 align="center">Inkarr</h1>

<p align="center">
  <b>Request eBooks the way you request movies in Seerr.</b><br>
  Discover books via Hardcover, send approved requests to Chaptarr or your indexers, and open finished EPUBs straight in your reader.
</p>

<p align="center">
  <a href="https://github.com/johnkattenhorn/inkarr/actions/workflows/ci.yml"><img alt="CI" src="https://github.com/johnkattenhorn/inkarr/actions/workflows/ci.yml/badge.svg"></a>
  <a href="https://github.com/johnkattenhorn/inkarr/actions/workflows/release.yml"><img alt="Release" src="https://github.com/johnkattenhorn/inkarr/actions/workflows/release.yml/badge.svg"></a>
  <a href="https://github.com/johnkattenhorn/inkarr/releases"><img alt="Latest release" src="https://img.shields.io/github/v/release/johnkattenhorn/inkarr?color=f59e0b"></a>
  <a href="LICENSE"><img alt="License: MIT" src="https://img.shields.io/badge/license-MIT-3b82f6"></a>
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512bd4">
  <img alt="React 19" src="https://img.shields.io/badge/React-19-0ea5e9">
  <img alt="Platforms" src="https://img.shields.io/badge/platforms-amd64%20%7C%20arm64-64748b">
</p>

<p align="center">
  <img src="docs/screenshots/discover.png" alt="Inkarr Discover eBooks view" width="920">
</p>

> **Inspiration and credit:** Inkarr is a clean-room .NET 10 and React 19 build inspired by the design, workflow, and UX of **[Spokarr](https://github.com/BlugDeg/Spokarr)** by **[BlugDeg](https://github.com/BlugDeg)**. Inkarr is strictly eBook-first. If you want an audiobook request manager for Audible and Audiobookshelf, run Spokarr, and connect the two with Inkarr's built-in Spokarr companion.

---

## Why Inkarr

Household members should not have to learn Readarr, Chaptarr, Prowlarr, or Usenet scoring rules to grab a book for their e-reader. Inkarr puts a fast, mobile-friendly request UI in front of your existing stack:

- **Hardcover-first catalog:** Browse Popular, New Releases, genres, authors, and series using [Hardcover](https://hardcover.app) (`hc:<id>` native references) with automatic fallback to Open Library and Google Books.
- **Chaptarr eBook-only dispatch:** Sends approved requests to Chaptarr with `ebookMonitored: true` and `audiobookMonitored: false`, so eBook requests never accidentally trigger audiobook grabs.
- **Direct indexer scoring and grab:** Search Prowlarr or Newznab (`7020`/`7000`) directly with eBook-aware scoring (`EPUB > KEPUB/AZW3 > MOBI > PDF`, rejecting audio and omnibus packs). Managers can inspect every scored release and grab straight to SABnzbd, qBittorrent, NZBGet, Transmission, or Deluge.
- **Safe library imports and direct downloads:** Completed downloads import into `Author/Title/Title.ext` with strict path containment, trigger a library scan, link straight into Audiobookshelf or BookLore, and offer one-click EPUB downloads.
- **Audiobook Companion (Spokarr):** Connect your Spokarr instance to see audiobook availability, narrator, and runtime on every book page, open available audiobooks in Audiobookshelf, or request missing ones through Spokarr in one click.
- **Accounts, invites, and OIDC SSO:** Local accounts (PBKDF2-SHA256, HttpOnly sessions, rate-limited login), shareable invite links with per-user permissions, and OpenID Connect SSO (PKCE + JWKS) for Authentik, Authelia, Pocket ID, or Keycloak.
- **Set and forget:** Follow authors and series for automatic new-release requests, sync Hardcover Want-to-Read shelves, import Goodreads CSV exports, receive Discord or ntfy notifications, and inspect secret-redacted logs in the UI.

## Screenshots

<table>
  <tr>
    <td width="68%" valign="top">
      <img src="docs/screenshots/book-detail.png" alt="Book detail with Audiobookshelf read link and Spokarr Audiobook Companion" width="100%">
      <br><sub><b>Book Detail:</b> Direct Read in Audiobookshelf, EPUB download, and Spokarr Audiobook Companion card.</sub>
    </td>
    <td width="32%" valign="top">
      <img src="docs/screenshots/mobile-discover.png" alt="Mobile PWA Discover view" width="100%">
      <br><sub><b>Mobile PWA:</b> Installable on iOS and Android.</sub>
    </td>
  </tr>
  <tr>
    <td valign="top">
      <img src="docs/screenshots/requests.png" alt="Requests queue with live progress and direct downloads" width="100%">
      <br><sub><b>Requests:</b> Live download progress, manual requests, scored release picker, and direct downloads.</sub>
    </td>
    <td valign="top">
      <img src="docs/screenshots/settings.png" alt="Integration settings panel" width="100%">
      <br><sub><b>Settings:</b> Encrypted API keys and live connection tests for every integration.</sub>
    </td>
  </tr>
</table>

## Quick Start (Docker Compose)

Inkarr ships as a single multi-architecture container (`linux/amd64`, `linux/arm64`) bundling the ASP.NET Core 10 API, the React 19 PWA, and SQLite (WAL mode) with zero external database dependencies.

Create a `docker-compose.yml` (or copy [docker-compose.yml](docker-compose.yml)):

```yaml
services:
  inkarr:
    image: ghcr.io/johnkattenhorn/inkarr:latest
    container_name: inkarr
    restart: unless-stopped
    ports:
      - "5058:5058"
    environment:
      TZ: Europe/London
      Inkarr__DataDir: /data
      Inkarr__LibraryDir: /ebooks
    volumes:
      - ./data:/data
      - /path/to/ebooks:/ebooks
      # Optional: mount download client output when using direct Prowlarr/Newznab grabs
      # - /path/to/downloads:/downloads
```

Start it and open `http://localhost:5058` to run the first-time owner setup wizard:

```bash
docker compose up -d
```

For Unraid users, a community template is included in [deploy/unraid/inkarr.xml](deploy/unraid/inkarr.xml). For step-by-step wiring of Hardcover, Chaptarr, Prowlarr, SABnzbd/qBittorrent, Audiobookshelf, Spokarr, OIDC SSO, and reverse proxies, read the **[Setup Guide](docs/setup-guide.md)**.

## Configuration

All integrations are configured through **Settings** in the web UI and stored encrypted in SQLite (`/data/inkarr.db`). Only bootstrap paths and host settings use environment variables:

| Variable | Default | Purpose |
| --- | --- | --- |
| `Inkarr__DataDir` | `/data` | Directory for `inkarr.db` and Data Protection encryption keys. |
| `Inkarr__LibraryDir` | `/ebooks` | Root directory for imported eBooks and direct browser downloads. |
| `ASPNETCORE_URLS` | `http://+:5058` | Listening address inside the container. |
| `TZ` | `UTC` | Container timezone for logs and timestamps. |

### Health and Monitoring Endpoints

- `GET /alive`: Liveness probe (`200 OK` JSON).
- `GET /health`: Readiness probe including SQLite database connectivity (`200 OK` JSON).
- The container image includes `sqlite3`, so host backup scripts using SQLite online `.backup` work out of the box.

## Local Development

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/)
- [Node.js 22+](https://nodejs.org/)

### One-command dev with .NET Aspire

```bash
dotnet run --project src/Inkarr.AppHost
```

This starts `Inkarr.Api`, the Vite React 19 dev server with `/api` proxy, and the Aspire dashboard (traces, logs, and metrics).

### Running API and UI separately

```bash
# Backend (.NET 10 API + Scalar OpenAPI docs at /scalar/v1)
dotnet run --project src/Inkarr.Api

# Frontend (React 19 + Vite)
cd web
npm ci
npm run dev
```

### Tests and Quality Checks

```bash
# Backend build, format verification, and TUnit test suites
dotnet build --no-incremental
dotnet format --verify-no-changes
dotnet test

# Frontend typecheck, ESLint, Prettier, OpenAPI drift check, and Vitest
cd web
npm run check
npm run api:check
npm test
```

## Documentation

- **[Setup Guide](docs/setup-guide.md):** Configuring Hardcover, Chaptarr, Prowlarr, download clients, Audiobookshelf/BookLore, Spokarr Companion, OIDC SSO, and reverse proxies.
- **[Architecture](docs/architecture.md):** Vertical-slice structure, OpenAPI-first client generation, background workers, and [Architecture Decision Records](docs/adr/).
- **[Contributing](CONTRIBUTING.md):** Development workflow, code standards, and PR guidelines.
- **[Security](SECURITY.md):** Security design and private vulnerability reporting.
- **[Changelog](CHANGELOG.md):** Release history.

## Legal

Inkarr is a search and request automation tool. It does not host, index, or provide copyrighted content. You are responsible for complying with the laws of your jurisdiction and the terms of the services you connect.

## License

[MIT](LICENSE)
