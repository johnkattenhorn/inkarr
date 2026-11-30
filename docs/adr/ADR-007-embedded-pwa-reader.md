# ADR-007: Minimal Embedded PWA EPUB Reader with Progress Sync

- **Status:** Accepted
- **Date:** 2026-11-30

## Context

Inkarr already supports external e-reader libraries (BookLore, Audiobookshelf, Kavita, Komga, Calibre-Web / CWA), universal download and mobile Share Sheet handoff, authenticated OPDS 1.2 feeds for native tablet/mobile apps, and admin SMTP Send-to-Kindle delivery.

Users running Inkarr with only a mounted local folder (or opening a newly acquired EPUB on a phone or tablet without installing a separate reader app) still benefit from an immediate, distraction-free "Read in Inkarr" option inside the existing PWA.

At the same time, Inkarr must not bloat into a full reading platform with annotations, DRM removal, comic/PDF rendering engines, or heavy third-party frameworks.

## Decision

1. **Lazy-loaded `foliate-js` EPUB reader (`#/read/{bookRef}`):**
   - Render EPUB files in a dedicated full-screen route outside the main sidebar shell, dynamically imported via `React.lazy` so the main catalog bundle remains small.
   - Deliberately limit built-in reader features to: paginated/swipe navigation, tap-centre chrome toggle, Table of Contents drawer, Light/Sepia/Dark themes, font size and line-height preferences, per-user CFI progress sync, and optional Cache Storage offline saving (`inkarr-offline-books-v1`).
   - Non-EPUB formats (PDF, CBZ/CBR, AZW3, MOBI) continue to use Download, Mobile Share Sheet, OPDS, Send-to-Kindle, or external Library Adapters.

2. **Per-user SQLite reading progress (`reading_progress`):**
   - Store `(UserId, BookKey)` composite rows containing `BookRef`, `Title`, `PrimaryAuthor`, `CoverUrl`, `Cfi` (max 512 chars), `Fraction` (`0.0..1.0`), `ChapterLabel` (max 256 chars), and `UpdatedAt`.
   - Every `/api/reader/progress` endpoint is strictly scoped to the authenticated actor (`UserId`); users cannot read or modify another user's progress.
   - Surface recent entries in a **Continue Reading** row on Discover and mirror the latest CFI in `localStorage` for offline resilience.

3. **Defense-in-depth security model for untrusted EPUB content:**
   - **Strict CSP:** Relax SPA CSP in `Program.cs` strictly for `blob:` resources required by `foliate-js` (`frame-src`, `img-src`, `font-src`, `style-src`) while keeping `script-src 'self'`, `object-src 'none'`, and `frame-ancestors 'none'` unchanged.
   - **No `allow-scripts` in EPUB iframes:** Strip `allow-scripts` from `foliate-js`'s iframe `sandbox` attribute at Vite build time so chapter iframes run strictly with `sandbox="allow-same-origin"`.
   - **EPUB markup sanitization:** Parse every EPUB XHTML/HTML/SVG resource before creating `blob:` URLs, removing `<script>`, `<iframe>`, `<object>`, `<embed>`, `<applet>`, `<base>`, `<meta http-equiv="refresh">`, `on*` event attributes, and `javascript:` / `vbscript:` / `data:text/html` URIs, and ignoring embedded `.js` entries.
   - **File containment:** Serve EPUB bytes from `GET /api/reader/books/{bookRef}/file` using `SafeLocalFile.ResolveExistingWithinRoot` (rejecting path traversal and symlinks) and ZIP (`PK\x03\x04`) magic-byte verification.

## Consequences

- Phone and tablet users get instant, zero-setup EPUB reading with cross-device progress sync and optional offline reading.
- Untrusted EPUBs cannot execute script inside Inkarr's origin, even if a chapter attempts script injection.
- Users wanting advanced annotations, TTS, or PDF/comic rendering remain first-class citizens via OPDS 1.2, Mobile Share Sheet, Send-to-Kindle, and Library Adapters.
