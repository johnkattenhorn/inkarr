# ADR-005: Chaptarr-First Acquisition with Direct Prowlarr/Newznab Fallback

- **Status**: Accepted
- **Date**: 2026-11-29

## Context

Readarr is archived and broken due to its retired metadata backend. Chaptarr is the active unified successor supporting both eBooks and audiobooks, syncing Prowlarr indexers, managing format quality profiles, and importing files. However, some users want manual release inspection ("View releases") or prefer running without Chaptarr.

## Decision

Support **Chaptarr** as the primary acquisition backend (handing over `hc:<id>` / `isbn:` with `ebookMonitored: true, mediaType: "ebook"`), alongside a **Direct** acquisition mode using Prowlarr/Newznab (`7020`/`7000`), a pure domain `ReleaseScorer`, and direct download clients (qBittorrent, SABnzbd, NZBGet, Transmission, Deluge).

## Consequences

- Highest automated hit rate and format quality for households running Chaptarr + Prowlarr/MAM/Usenet.
- Admins retain full visibility and manual release picking when automation misses, and standalone deployments work without Chaptarr.
