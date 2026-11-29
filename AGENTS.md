# Inkarr — Agent & Contributor Instructions

## Project Profile

| Field | Value |
|---|---|
| Tenants now | one |
| Tenants later | one |
| Users now | many |
| Users later | many |

Users share a single household/instance library; sign-in, roles (`Owner`, `Admin`, `User`), permissions (`CanRequest`, `AutoApprove`, `ManageRequests`), and actor tracking apply on every command.

## Project Map

- `src/Inkarr.Domain/` — Pure domain core: Vogen IDs and value objects, entities with private state, `ReleaseScorer`, zero I/O. References only `Vogen` and `ErrorOr` (enforced by MSBuild).
- `src/Inkarr.Infrastructure/` — EF Core SQLite `InkarrDbContext`, migrations, Vogen EF converters, and one Anti-Corruption Layer adapter per external API (Hardcover, Open Library, Google Books, Chaptarr, Prowlarr/Newznab, download clients, BookLore, Audiobookshelf, OIDC, Discord/ntfy).
- `src/Inkarr.Features/` — Vertical slices (`public static class` per use case with `Request`, `Response`, `Validator`, `Handler : IHandler<,>`). No ASP.NET Core reference (enforced by MSBuild).
- `src/Inkarr.Api/` — Thin ASP.NET Core 10 Minimal API host (`TypedResults`, `ProblemDetails`, OpenAPI + Scalar, NetEscapades security headers, `/alive` and `/health`, hosted `PeriodicTimer` background jobs, static React SPA).
- `web/` — React 19 + TypeScript + Vite mobile-first PWA. Uses `openapi-fetch` generated from the .NET OpenAPI document and TanStack Query.
- `tests/` — TUnit test projects (`Inkarr.Domain.Tests`, `Inkarr.Features.Tests`, `Inkarr.Api.Tests`). Tests touch real SQLite temp databases and hand-written fakes for external HTTP APIs (no mocking libraries, no EF InMemory).
- `docs/adr/` — Architecture Decision Records.

## Rules

- References run strictly one way: `Domain` → `Infrastructure` → `Features` → `Api`.
- Every handler returns `ErrorOr<T>` and has a required `CancellationToken`.
- Endpoints `Match` `ErrorOr<T>` into `TypedResults` unions and map errors through one `ToProblem()`.
- Secrets are encrypted at rest and never returned by API endpoints or written to logs.
- Update `CONTEXT.md` whenever a new domain term is introduced.
