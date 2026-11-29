# ADR-003: Hardcover Primary Catalog with Open Library & Google Books Fallback

- **Status**: Accepted
- **Date**: 2026-11-29

## Context

Unlike audiobooks (where Audible provides a de-facto catalog keyed by ASIN), eBooks have no single universal catalog identifier. Hardcover provides high-quality covers, series ordering, trending discovery, and native `hc:<id>` identifiers that match Chaptarr directly — but requires an API key.

## Decision

Introduce a typed `BookRef` domain value object (`hc:<id>`, `ol:<workId>`, `gb:<volumeId>`, `manual:<id>`) alongside optional `Isbn13`/`Isbn10`. Use **Hardcover GraphQL** as the primary catalog provider when configured, with **Open Library** and **Google Books** as automatic fallbacks and ISBN/metadata enrichers.

## Consequences

- Zero coupling to Amazon ASINs.
- Native 1:1 handoff to Chaptarr when books come from Hardcover (`hc:<id>`), avoiding fragile title matching.
- Inkarr remains usable out of the box even before a Hardcover API token is configured.
