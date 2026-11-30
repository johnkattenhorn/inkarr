# Security Policy

## Supported Versions

Security fixes are published on the latest `0.x` release line on `main` and pushed to `ghcr.io/johnkattenhorn/inkarr`.

| Version | Supported |
| --- | --- |
| Latest `0.x` | Yes |
| Older tags | Upgrade to latest |

## Reporting a Vulnerability

Please **do not** report security vulnerabilities in public GitHub issues.

Instead, report them privately using **[GitHub Security Advisories](https://github.com/johnkattenhorn/inkarr/security/advisories/new)** on this repository. Include:

- Affected version or commit SHA
- Steps to reproduce or proof of concept
- Potential impact (authentication bypass, secret leakage, path traversal, SSRF, XSS, etc.)

You can expect an acknowledgement within 72 hours and a coordinated fix timeline before public disclosure.

## Security Architecture Notes

Inkarr is designed to be exposed behind a reverse proxy (HTTPS) for household access:

- **Authentication & Sessions:** Local passwords use PBKDF2-SHA256 with per-user salts. Sessions use random 256-bit tokens stored hashed in SQLite, issued via `HttpOnly`, `SameSite=Lax`, `Secure` (over HTTPS) cookies. Login and invite redemption endpoints are IP rate-limited.
- **OIDC SSO:** Uses Authorization Code flow with PKCE and JWKS signature validation.
- **Secret Storage:** API keys, download client passwords, Discord webhooks, ntfy tokens, and Spokarr credentials are encrypted at rest with ASP.NET Core Data Protection (`/data/keys`), never echoed back on `GET /api/settings/*`, and redacted in the in-memory log viewer.
- **File Safety:** Direct eBook downloads and `SafeEbookImporter` canonicalize every path through `SafeFilePath` and reject traversal, null bytes, and symlinks escaping `Inkarr__LibraryDir`.
- **XML & Outbound Safety:** Newznab XML parsing disables DTD processing and external entity resolution (XXE-safe). Integration URLs enforce `http://` or `https://` schemes.
- **Security Headers:** `/api/*` routes send `Content-Security-Policy: default-src 'none'; frame-ancestors 'none'`. Non-API SPA routes send a strict self-hosted CSP (`script-src 'self'`, `object-src 'none'`, `frame-ancestors 'none'`) with `X-Content-Type-Options: nosniff` and `Referrer-Policy: no-referrer`.
- **Container Hardening:** Runs as a non-root user (`inkarr` or custom `user: UID:GID`). Multi-arch GHCR images include SPDX SBOMs and build provenance attestations.
