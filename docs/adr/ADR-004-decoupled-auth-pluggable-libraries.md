# ADR-004: Decoupled Local + OIDC Auth and Pluggable Library Adapters

- **Status**: Accepted
- **Date**: 2026-11-29

## Context

Self-hosted eBook readers are fragmented across BookLore, Calibre-Web-Automated, Kavita, Komga, Audiobookshelf, and plain folder setups. Hard-coupling sign-in and availability checks to a single reader server (as Spokarr does with Audiobookshelf) would lock out most eBook users.

## Decision

Own authentication inside Inkarr using **local accounts** (hashed passwords + HttpOnly session cookies + invite links) and optional **OIDC SSO** (Authorization Code + PKCE + JWKS validation).

Treat reader/library servers as pluggable `ILibraryAdapter` implementations, starting with **BookLore**, **Audiobookshelf**, and **Local Folder**.

## Consequences

- Inkarr works with any eBook reader stack and lets households switch readers without migrating user accounts.
- Adding future library servers (CWA, Kavita, Komga) requires adding one Infrastructure adapter without touching Auth or Domain slices.
