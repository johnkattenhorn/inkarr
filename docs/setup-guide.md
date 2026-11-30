# Setup Guide

This guide walks through configuring Inkarr after starting the container.

## 1. First-Time Owner Account

Open `http://<host>:5058` (or your HTTPS reverse proxy URL). On an empty database, Inkarr shows the owner setup wizard. Create the owner account with a strong password.

To add household members later, go to **Users & Invites**, generate an invite link, choose their default permissions (`canRequest`, `autoApprove`, `manageRequests`), and send them the link.

## 2. Catalog Provider (Hardcover)

Hardcover gives the best discovery rows, series order, and cover artwork, and matches Chaptarr's native `hc:<id>` identifiers.

1. Open [hardcover.app/account/api](https://hardcover.app/account/api) and copy your personal API token.
2. In Inkarr, go to **Settings → Catalog**.
3. Set Primary Provider to **Hardcover**, paste your token, pick your Discover genres, and click **Save catalog settings**.
4. Click **Test Hardcover** to confirm connectivity.

If Hardcover is unavailable or unconfigured, Inkarr falls back to Open Library and Google Books automatically.

## 3. Acquisition Backend (Chaptarr eBooks)

If you already run [Chaptarr](https://github.com/Chaptarr/chaptarr) to manage your book library:

1. In Chaptarr, make sure you have a dedicated **eBooks** root folder (for example `/books`), an eBook Quality Profile, and an eBook Metadata Profile.
2. In Inkarr, go to **Settings → Acquisition Backend (Chaptarr eBooks)**.
3. Enter your Chaptarr URL (for example `http://chaptarr:8789` on the same Docker network) and Chaptarr API key.
4. Click **Test & load profiles**, then select your eBook root folder, quality profile, and metadata profile.
5. Set **Remote path prefix** (what Chaptarr sees, e.g. `/books`) and **Local path prefix** (where the same folder is mounted in Inkarr, e.g. `/ebooks`) so direct browser downloads work.

Inkarr always dispatches to Chaptarr with `ebookMonitored: true` and `audiobookMonitored: false`.

## 4. Direct Indexers and Download Clients (Optional)

You can use direct indexers either standalone (without Chaptarr) or alongside Chaptarr so managers can click **View releases → Grab** when an automatic search misses a release.

### Prowlarr or Newznab

1. Go to **Settings → Direct Indexers**.
2. Enable Prowlarr (categories `7020,7000` for eBooks) and enter the URL and API key.
3. **Multi-host tip:** If your download client (such as SABnzbd) runs on a *different* container host or LXC than Prowlarr, configure Prowlarr using a **LAN IP or hostname reachable by the download client** (for example `http://192.168.1.50:9696` rather than `http://prowlarr:9696`). Prowlarr embeds its request host into download URLs, so the download client must be able to reach that address to fetch the NZB or torrent.

### Download Clients

Inkarr supports **SABnzbd**, **qBittorrent**, **NZBGet**, **Transmission**, and **Deluge**.

1. Mount your shared download directory into Inkarr (for example `- /path/to/downloads:/downloads`).
2. Go to **Settings → Download Clients**, enable your client, set its category (for example `ebooks` or `chaptarr`), and configure **Remote path prefix** → **Local path prefix** so Inkarr can read completed files and import them cleanly into `/ebooks/Author/Title/Title.ext`.
3. Click **Test** to verify credentials before saving.

## 5. eBook Library & Reader Adapter

Go to **Settings → Library**:

- **Audiobookshelf:** Set internal URL (`http://audiobookshelf:80`), public URL (`https://audiobookshelf.example.com`), API token, and your eBooks library ID. Owned books get direct **Read in Audiobookshelf** links, and imports trigger a library scan.
- **BookLore:** Set internal/public URL and API token for ownership checks, scan triggers, and deep links.
- **Kavita:** Set internal URL (`http://kavita:5000`), public URL (`https://kavita.example.com`), your Kavita API / OPDS key, and optional Book Library ID (auto-detects the Book library when left blank). Owned books get direct **Read in Kavita** links, and imports trigger a library scan.
- **Komga:** Set internal URL (`http://komga:25600`), public URL, API key (`X-API-Key`, or Username + Password for Basic Auth), and optional Library ID. Owned books get direct **Read in Komga** links, and imports trigger a library scan.
- **Calibre-Web / CWA:** Set internal URL (`http://calibre-web-automated:8083`), public URL, Username, and Password. Inkarr reads the OPDS feed (`/opds/books`) for ownership detection and provides direct **Read in CalibreWeb** links (CWA watches its ingest folder automatically).
- **Local Folder:** Scans `Inkarr__LibraryDir` directly with no external reader required.

### Built-in OPDS 1.2 Feed (Tablet & Mobile Reader Apps)

Every signed-in user can open **My Reader** in the sidebar to generate a personal OPDS token and connect any OPDS-compatible tablet or mobile app (**Yomu**, **Panels**, **MapleRead**, **Readest**, **KOReader**, **Moon+ Reader**, **PocketBook**) directly to `https://inkarr.example.com/opds` using HTTP Basic Auth (username + generated OPDS token). The feed exposes **My Requested Books**, **Recently Added**, **All Library Books**, and **Search**.

### Send to Kindle (SMTP Email Delivery)

1. Go to **Settings → Email & Delivery (SMTP)**, enter your SMTP host, port, security mode (`StartTls` / `SslOnConnect`), credentials, and From address, then click **Send test email**.
2. Household members add their `@kindle.com` address on **My Reader** (and optionally enable **Auto-send completed requests to Kindle**) and whitelist Inkarr's From address in Amazon's Approved Personal Document E-mail List.
3. Inkarr sends EPUB and PDF files up to the configured attachment cap (default 45 MB).

### Built-in PWA EPUB Reader

Any available `.epub` or `.kepub` file in `Inkarr__LibraryDir` can also be read directly in Inkarr on phones, tablets, or desktops via **Read in Inkarr** on the Book Detail page. Inkarr syncs per-user reading position (`CFI` and percentage) in SQLite to power the **Continue Reading** row on **Discover**, supports Light/Sepia/Dark themes, font size/line-spacing preferences, a Table of Contents drawer, and optional **Save Offline** caching in browser Cache Storage.

## 6. Audiobook Companion (Spokarr)

If you also run [Spokarr](https://github.com/BlugDeg/Spokarr) for audiobooks:

1. Go to **Settings → Audiobook Companion (Spokarr)**.
2. Enable the companion, enter the internal URL (`http://spokarr:5057`), your public browser URL (`https://spokarr.example.com`), and a Spokarr companion username and password.
3. Choose whether signed-in household members (with `canRequest`) can submit audiobook requests or restrict them to managers.
4. Click **Save Spokarr settings** and **Test connection**.

Every Book Detail page will now show whether an audiobook edition is available in Audiobookshelf (**Listen in Audiobookshelf**), already requested in Spokarr, or ready to request in one click (**Request Audiobook**).

## 7. Single Sign-On (OIDC)

Inkarr supports any standard OpenID Connect provider (Authentik, Authelia, Pocket ID, Keycloak):

1. In your IdP, create an OAuth2/OIDC application with Authorization Code flow and PKCE.
2. Add the redirect URI shown in **Settings → Single Sign-On (OIDC)**: `https://inkarr.example.com/api/auth/oidc/callback`.
3. Enter the Issuer URL, Client ID, and optional Client Secret in Inkarr, click **Test discovery**, then save.

OIDC matches existing Inkarr accounts by the configured username claim (default `preferred_username`), so invite users into Inkarr first.

## 8. Reverse Proxy (Traefik / Nginx / Caddy)

Inkarr listens on HTTP port `5058` and reads `X-Forwarded-For` and `X-Forwarded-Proto` automatically.

- Expose Inkarr behind HTTPS without forward-auth middleware if you want household members to use Inkarr's built-in login, OIDC button, and invite links from outside your LAN.
- Example Traefik file-provider route:

```yaml
http:
  routers:
    inkarr:
      rule: "Host(`inkarr.example.com`)"
      entryPoints:
        - https
      service: inkarr
      tls:
        certResolver: cloudflare
  services:
    inkarr:
      loadBalancer:
        servers:
          - url: "http://inkarr:5058"
```

## 9. Backups

Inkarr stores all application state in `/data/inkarr.db` (SQLite WAL) and Data Protection encryption keys in `/data/keys/`. Back up `/data` regularly. Because `sqlite3` is installed inside the container, you can take safe online backups without stopping Inkarr:

```bash
docker exec inkarr sqlite3 /data/inkarr.db ".backup '/tmp/inkarr.db.bak'"
docker cp inkarr:/tmp/inkarr.db.bak ./inkarr.db.bak
```

If you lose `/data/keys/`, stored integration secrets cannot be decrypted and must be re-entered in Settings.
