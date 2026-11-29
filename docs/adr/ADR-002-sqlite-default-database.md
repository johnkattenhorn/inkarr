# ADR-002: SQLite (WAL) as Default Persistence

- **Status**: Accepted
- **Date**: 2026-11-29

## Context

Self-hosted `*arr` and request tools (Radarr, Sonarr, Chaptarr, Spokarr) thrive when they run with a single volume mount (`/data`) and no mandatory external database server. At the same time, flat JSON files lack transactional guarantees, migrations, and safe concurrent querying.

## Decision

Use **SQLite** via EF Core (`Microsoft.EntityFrameworkCore.Sqlite`) stored at `DATA_DIR/inkarr.db` with WAL journal mode and automatic startup migrations.

All tests that touch persistence run against real SQLite temporary database files — never EF Core InMemory.

## Consequences

- Zero external infrastructure required for Docker or Unraid deployments.
- Full ACID transactions, schema migrations, and relational integrity.
- Single-instance write concurrency fits a single-tenant household deployment (`Tenants: one / one`).
