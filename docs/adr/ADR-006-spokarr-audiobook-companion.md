# ADR-006: Companion Spokarr Integration for Audiobooks

- **Status:** Accepted
- **Date:** 2026-11-30
- **Issue:** [#2](https://github.com/johnkattenhorn/inkarr/issues/2)

## Context

Users browsing eBooks in Inkarr often want to know whether an audiobook version already exists in their library or request the audiobook edition at the same time. At the same time, [Spokarr](https://github.com/BlugDeg/Spokarr) already excels at Audible catalog matching (narrators, abridged vs. unabridged, regional stores) and audiobook download/import workflows.

We considered two approaches:
1. Build native dual-format (eBook + Audiobook) search, Audible matching, and Chaptarr audiobook dispatch inside Inkarr.
2. Keep Inkarr eBook-first and add an optional server-side **Audiobook Companion** adapter that talks to a user's existing Spokarr instance.

## Decision

Implement an optional server-side **Spokarr Audiobook Companion** integration:

- Admins configure a single Spokarr companion endpoint (internal URL, public URL, username, encrypted password) and an `AllowMemberRequests` toggle under **Settings → Audiobook Companion (Spokarr)**.
- On Book Detail pages, Inkarr queries Spokarr asynchronously (`GET /api/catalog/books/{bookRef}/audiobook`), matches the best Audible edition using `AudiobookMatcher` (preferring exact title match, author surname match, available status, and unabridged editions), and renders an inline Audiobook card without blocking eBook actions.
- Signed-in users with permission can submit one-click audiobook requests (`POST /api/catalog/books/{bookRef}/audiobook/request`), proxied to Spokarr's `POST /api/requests`.
- Spokarr credentials and session cookies remain strictly server-side; non-JSON or unreachable responses degrade gracefully to an `unavailable` state.

## Consequences

- **Positive:** Inkarr stays focused, clean, and true to its eBook-only scope while giving households a single browsing experience across eBooks and audiobooks.
- **Positive:** Reuses Spokarr's Audible region, narrator matching, and Audiobookshelf availability logic without duplicating code or queues.
- **Trade-off:** Requests submitted through Inkarr appear under the configured Spokarr companion account rather than per-user Spokarr accounts (acceptable for v1; per-user mapping can be layered later if needed).
