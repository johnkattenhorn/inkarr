# Architecture

Inkarr is a single-container web application built with **ASP.NET Core 10 Minimal APIs**, **React 19 + TypeScript**, and **SQLite (WAL mode)**.

## High-Level Flow

```mermaid
flowchart LR
  Browser["React 19 PWA"] <-->|"openapi-fetch (typed JSON)"| Api["Inkarr.Api (.NET 10)"]
  Api --> Features["Inkarr.Features (Vertical Slices + ErrorOr)"]
  Features --> Domain["Inkarr.Domain (Pure Core)"]
  Features --> Infra["Inkarr.Infrastructure"]
  Infra --> Db[("SQLite WAL (/data/inkarr.db)")]
  Infra --> Catalog["Hardcover / Open Library / Google Books"]
  Infra --> Acq["Chaptarr / Prowlarr / Newznab / Download Clients"]
  Infra --> Lib["Audiobookshelf / BookLore / Local Folder"]
  Infra --> Spokarr["Spokarr Audiobook Companion"]
```

## Solution Layout

| Project / Folder | Responsibility |
| --- | --- |
| `src/Inkarr.Domain` | Pure domain model: entities, strongly-typed Vogen IDs (`BookRef`, `UserId`, `RequestId`), `ReleaseScorer`, `AudiobookMatcher`, `SafeFilePath`, and `GoodreadsCsvParser`. Zero I/O dependencies. |
| `src/Inkarr.Infrastructure` | EF Core SQLite persistence, `SqliteSchemaUpgrader` (idempotent startup migrations), `DataProtectionSecretProtector`, PBKDF2 password hashing, and external HTTP adapters. |
| `src/Inkarr.Features` | Vertical-slice use cases implementing `IHandler<TRequest, TResponse>` returning `ErrorOr<T>`. Registered via Scrutor with validation and logging decorators. |
| `src/Inkarr.Api` | Thin Minimal API route mappings, HttpOnly session middleware, RBAC endpoint filters, split API/SPA security headers, background workers (`RequestPollingWorker`, `FollowPollingWorker`), and build-time OpenAPI generation. |
| `src/Inkarr.ServiceDefaults` | Shared OpenTelemetry tracing/metrics/logging and `/alive` + `/health` endpoints. |
| `src/Inkarr.AppHost` | .NET Aspire orchestrator for single-command local development (`Inkarr.Api` + Vite dev server). |
| `web/` | React 19 + TypeScript strict PWA, TanStack Query, `openapi-fetch` client generated from `openapi/Inkarr.Api.json`, tested with Vitest and MSW. |

## Contract-First API Pipeline

1. Building `Inkarr.Api` runs `Microsoft.Extensions.ApiDescription.Server` to write `openapi/Inkarr.Api.json`.
2. `cd web && npm run api:gen` runs `openapi-typescript` to generate `web/src/api/schema.d.ts`.
3. CI runs `npm run api:check` to guarantee the frontend schema never drifts from the backend OpenAPI spec.

## Background Workers

- **`RequestPollingWorker` (every 15s):** Polls active Chaptarr and download-client requests, updates progress/ETA, detects 30-minute stalls, imports completed downloads via `SafeEbookImporter` into `Author/Title/Title.ext`, triggers library scans, fires Discord/ntfy alerts, and retries failed grabs on a `1h / 6h / 24h` backoff schedule.
- **`FollowPollingWorker` (hourly):** Checks followed authors and series against the catalog provider and creates requests for newly discovered books when `autoRequest` is enabled.

## Architecture Decision Records

| ADR | Decision |
| --- | --- |
| [ADR-001](adr/ADR-001-architecture-single-container.md) | Single-container deployment bundling ASP.NET Core 10 API + React SPA |
| [ADR-002](adr/ADR-002-sqlite-default-database.md) | SQLite WAL as the default zero-config database |
| [ADR-003](adr/ADR-003-catalog-hardcover-fallback.md) | Hardcover primary catalog with Open Library and Google Books fallback |
| [ADR-004](adr/ADR-004-decoupled-auth-pluggable-libraries.md) | Decoupled local/OIDC authentication and pluggable library adapters |
| [ADR-005](adr/ADR-005-chaptarr-first-acquisition.md) | Chaptarr-first eBook acquisition with direct indexer fallback |
| [ADR-006](adr/ADR-006-spokarr-audiobook-companion.md) | Companion integration with Spokarr for audiobooks instead of duplicating audiobook management |
