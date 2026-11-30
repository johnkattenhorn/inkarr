# Inkarr — Domain Glossary (`CONTEXT.md`)

Use these exact terms in code, APIs, UI copy, and documentation:

- **BookRef**: Canonical typed identifier for a book across catalog sources: `hc:<id>` (Hardcover), `ol:<workId>` (Open Library), `gb:<volumeId>` (Google Books), or `manual:<id>` (user-entered).
- **Book**: A catalog entry (title, subtitle, authors, series, ISBN-10/13, page count, language, release date, cover, genres) representing a work/edition a user can request.
- **Format**: Preferred or detected eBook file format (`Epub`, `Kepub`, `Azw3`, `Mobi`, `Pdf`, `Any`).
- **BookRequest**: A user's request for a Book, moving through `Pending` → `Searching` → `Downloading` → `Processing` → `Available` (or terminal/retryable `Declined`, `NotFound`, `Failed`).
- **Acquisition Backend**: The system that fetches an approved request — either **Chaptarr** (delegated `*arr` backend) or **Direct** (Prowlarr/Newznab release search + scoring + download client).
- **Release**: A single candidate NZB or torrent returned by an indexer, scored by `ReleaseScorer` against the requested Book and Format.
- **Library Adapter**: A pluggable reader/library integration (**BookLore**, **Audiobookshelf**, **Kavita**, **Komga**, **Calibre-Web / CWA**, or **Local Folder**) used to check whether a Book is already available, trigger scans/ingests, and deep-link to reading.
- **Follow**: A per-user subscription to an Author or Series that surfaces new releases and optionally auto-requests them through the user's normal approval permissions.
- **Reading List**: Books synced from a user's external Want-to-Read source (Hardcover API or Goodreads CSV export).
- **Reader Profile**: Per-user reading preferences (`PreferredFormat`), hashed show-once OPDS feed token, and device delivery settings managed on **My Reader**.
- **OPDS Feed**: Authenticated OPDS 1.2 Atom XML catalog (`/opds`) served over HTTP Basic Auth for native tablet and mobile e-reader apps.
- **Reading Progress**: Per-user EPUB reading position (`BookKey`, `Cfi`, `Fraction`, `ChapterLabel`, `UpdatedAt`) synced between the embedded PWA reader and SQLite to power **Continue Reading** across devices.
