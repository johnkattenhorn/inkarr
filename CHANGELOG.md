# Changelog

All notable changes to Inkarr are documented in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project uses [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.2.0] - 2026-11-30

### Added
- **Kavita, Komga & Calibre-Web / CWA Library Adapters (`#3`, `#4`):** Full pluggable library support across BookLore, Audiobookshelf, Kavita (JWT auth with automatic 401 refresh), Komga (`X-API-Key` / Basic Auth), Calibre-Web / CWA (authenticated OPDS Atom XML), and Local Folder.
- **Universal Owned-Book Download & Mobile Share Sheet (`#5`):** Download or 1-tap hand off (`Open in Reader App` via Web Share API) any owned eBook in `Inkarr__LibraryDir`, including remote-adapter local-folder fallback and byte-range streaming.
- **My Reader Profile & Authenticated OPDS 1.2 Feed (`#6`):** Per-user **My Reader** page (`#/profile`) with show-once SHA-256 hashed OPDS tokens and an HTTP Basic Auth `/opds` Atom XML catalog (**My Requested Books**, **Recently Added**, **All Library Books**, **OpenSearch**) for native tablet and mobile reader apps.
- **Admin SMTP Settings & Per-User Send-to-Kindle (`#7`):** Encrypted admin SMTP settings (`MailKit`), streaming MIME EPUB/PDF delivery, attachment size limits, SSRF/cleartext-auth/credential-reuse guards, per-user Kindle email, and optional post-commit auto-send when requests become `Available`.
- **Minimal Embedded `foliate-js` PWA Reader & Progress Sync (`#8`, ADR-007):** Lazy-loaded distraction-free mobile/tablet EPUB reader (`#/read/{bookRef}`) with per-user SQLite CFI progress sync, **Continue Reading** on Discover, **Read in Inkarr** on Book Detail, TOC drawer, Light/Sepia/Dark themes, font/spacing controls, user-scoped Cache Storage **Save Offline** (wiped on sign-out), strict CSP, stripped iframe `allow-scripts`, XHTML/SVG/CSS sanitizer, and EPUB ZIP archive bounds.
- Polished documentation suite: Setup Guide, Architecture guide, ADR-006, ADR-007, Contributing guide, Security policy, Code of Conduct, Changelog, GitHub issue/PR templates, and clean UI screenshots.

## [0.1.4] - 2026-11-30

### Added
- **Spokarr Audiobook Companion (`#2`):** Configure your Spokarr instance under Settings to show audiobook availability, narrator, and runtime on Book Detail pages, open owned audiobooks directly in Audiobookshelf, or submit one-click audiobook requests to Spokarr.
- Automatic SQLite schema upgrade for `spokarr_settings` on existing databases.

### Fixed
- Improved library item matching in `CompositeLibraryService` so subtitle-combined titles from Audiobookshelf (for example, `Title Subtitle`) resolve direct **Read in Audiobookshelf** item links, plus a fallback library link when an eBook is `Available`.

## [0.1.3] - 2026-11-30

### Fixed
- Updated the PWA service worker (`sw.js`, `inkarr-shell-v2`) to bypass cross-origin requests so external book cover artwork from Hardcover, Open Library, and Google Books is not blocked under `connect-src 'self'`.

## [0.1.2] - 2026-11-30

### Fixed
- Split security header middleware so `/api/*` keeps `Content-Security-Policy: default-src 'none'` while non-API SPA routes serve a strict SPA-compatible CSP without `Cross-Origin-Embedder-Policy: require-corp`, fixing blank production renders when served from the single-container image.

## [0.1.1] - 2026-11-29

### Fixed
- Avoided SQLite `DateTimeOffset` `ORDER BY` translation exceptions in `ListBookRequests` and `ListInvites`.
- Added `sqlite3` to the Alpine runtime container image so host backup scripts using online SQLite `.backup` work automatically.

## [0.1.0] - 2026-11-29

### Added
- Initial release of Inkarr (.NET 10 Minimal API + React 19 TypeScript PWA + SQLite WAL).
- Local owner setup wizard, PBKDF2 auth, HttpOnly sessions, IP rate limiting, RBAC, invite links, and OIDC SSO (PKCE + JWKS).
- Hardcover primary catalog with Open Library and Google Books fallback, Discover rows, Search, Author/Series/Genre browse, and Book Detail.
- Request and approval workflow, Chaptarr eBook-only dispatch (`ebookMonitored: true, audiobookMonitored: false`), BookLore/Audiobookshelf/Local Folder adapters, and safe EPUB downloads.
- Direct Prowlarr and XXE-safe Newznab release search with eBook scoring, manager Release Picker, Manual Request form, 5 download clients (SABnzbd, qBittorrent, NZBGet, Transmission, Deluge), safe `Author/Title/Title.ext` importer, stall detection, and backoff retries.
- Author/series follows with automatic polling, Hardcover Want-to-Read sync, Goodreads CSV import, Discord and ntfy notifications, secret-redacted Log Viewer, Unraid template, and `.NET Aspire` AppHost (`#1`).
- Multi-arch GHCR container workflow (`linux/amd64`, `linux/arm64`) with SBOM and build provenance.
