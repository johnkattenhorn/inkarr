# Contributing to Inkarr

Thanks for helping make Inkarr better. Bug reports, feature ideas, documentation fixes, and pull requests are all welcome.

## Before you start

- For anything larger than a small bug fix, open an issue first so we can agree on the scope and design before you spend time coding.
- Keep Inkarr focused on eBooks. Audiobook management belongs in [Spokarr](https://github.com/BlugDeg/Spokarr), which Inkarr integrates with through the Audiobook Companion.
- Never commit personal data, real hostnames, LAN IPs, email addresses, or API keys in code, fixtures, or screenshots.

## Local setup

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/) (pinned in [global.json](global.json))
- [Node.js 22+](https://nodejs.org/)

### Run with .NET Aspire (recommended)

```bash
dotnet run --project src/Inkarr.AppHost
```

Aspire starts `Inkarr.Api`, the Vite React 19 dev server with `/api` proxying, and the Aspire dashboard.

### Run backend and frontend separately

```bash
# Terminal 1: .NET 10 Minimal API + Scalar docs (/scalar/v1)
dotnet run --project src/Inkarr.Api

# Terminal 2: React 19 + Vite
cd web
npm ci
npm run dev
```

## Project structure

- `src/Inkarr.Domain`: Pure domain entities, Vogen value objects, `ReleaseScorer`, `AudiobookMatcher`, `SafeFilePath`, and `GoodreadsCsvParser`. No I/O or infrastructure dependencies.
- `src/Inkarr.Infrastructure`: EF Core SQLite WAL persistence, incremental schema upgrader, Data Protection secret encryption, and external HTTP clients (Hardcover, Open Library, Google Books, Chaptarr, Prowlarr, Newznab, download clients, BookLore, Audiobookshelf, Spokarr).
- `src/Inkarr.Features`: Vertical-slice request handlers (`IHandler<TRequest, TResponse>`) returning `ErrorOr<T>` outcomes.
- `src/Inkarr.Api`: Thin Minimal API endpoint mappings, HttpOnly session auth, RBAC filters, security headers, background polling workers, and build-time OpenAPI generation.
- `src/Inkarr.ServiceDefaults` & `src/Inkarr.AppHost`: OpenTelemetry, health checks, and .NET Aspire local orchestration.
- `web`: React 19 + TypeScript strict PWA using `openapi-fetch` + TanStack Query, tested with Vitest and MSW.

See [docs/architecture.md](docs/architecture.md) for more detail.

## Code quality expectations

The repository treats compiler and analyzer warnings as errors on both .NET and TypeScript. Before opening a PR, make sure every check passes:

```bash
# 1. Build backend and regenerate OpenAPI spec if endpoints changed
dotnet build --no-incremental

# 2. Verify C# formatting and run all TUnit suites
dotnet format --verify-no-changes
dotnet test

# 3. Regenerate TypeScript OpenAPI types if OpenAPI changed
cd web
npm run api:gen

# 4. Run TypeScript, ESLint (0 warnings), Prettier, OpenAPI drift check, Vitest, and production build
npm run check
npm run api:check
npm test
npm run build
```

## Pull request guidelines

- Keep PRs focused on a single vertical slice or bug fix.
- Add or update tests alongside behavior changes (domain unit tests, API integration tests with stubbed `HttpMessageHandler`, and Vitest/MSW UI tests).
- Never hit live external networks in unit or integration tests.
- If you add a new SQLite table or column, add an idempotent upgrade statement in `src/Inkarr.Infrastructure/Persistence/SqliteSchemaUpgrader.cs` so existing deployments upgrade cleanly on restart.
