import type {
  FoliateBook,
  FoliateRelocateDetail,
  FoliateTocItem,
  FoliateViewElement,
} from 'foliate-js/view.js';
import type { ReaderPreferences, ReaderTheme } from './offlineBooks.ts';
import { attachEpubSanitizer, isSafeExternalHref } from './sanitizeEpub.ts';

export type ReaderLocationUpdate = {
  readonly cfi: string;
  readonly fraction: number;
  readonly chapterLabel: string | null;
};

export type FoliateReaderHandle = {
  readonly toc: readonly FoliateTocItem[];
  readonly bookTitle: string | null;
  next: () => Promise<void>;
  prev: () => Promise<void>;
  goTo: (href: string) => Promise<void>;
  applyPrefs: (prefs: ReaderPreferences) => void;
  destroy: () => void;
};

const THEME_PALETTE: Record<ReaderTheme, { bg: string; fg: string; link: string }> = {
  light: { bg: '#ffffff', fg: '#1a1d24', link: '#2563eb' },
  sepia: { bg: '#f6eedc', fg: '#3b2f1e', link: '#8b4513' },
  dark: { bg: '#11151d', fg: '#e5e7eb', link: '#93c5fd' },
};

export function buildReaderStylesCss(prefs: ReaderPreferences): string {
  const palette = THEME_PALETTE[prefs.theme];
  return [
    `@namespace epub "http://www.idpf.org/2007/ops";`,
    `html, body {`,
    `  background: ${palette.bg} !important;`,
    `  color: ${palette.fg} !important;`,
    `  font-size: ${String(prefs.fontSize)}% !important;`,
    `  line-height: ${String(prefs.lineHeight)} !important;`,
    `}`,
    `p, li, blockquote, dd { line-height: ${String(prefs.lineHeight)} !important; }`,
    `a:link, a:visited { color: ${palette.link} !important; }`,
    `img, svg { max-width: 100% !important; height: auto !important; }`,
  ].join('\n');
}

function isFoliateView(el: HTMLElement): el is FoliateViewElement {
  return 'open' in el && 'init' in el && 'next' in el && 'prev' in el;
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null;
}

function extractBookTitle(book: FoliateBook): string | null {
  const raw = book.metadata?.title;
  if (typeof raw === 'string' && raw.trim().length > 0) {
    return raw.trim();
  }
  if (isRecord(raw)) {
    for (const val of Object.values(raw)) {
      if (typeof val === 'string' && val.trim().length > 0) {
        return val.trim();
      }
    }
  }
  return null;
}

async function assertZipEpubMagicBytes(blob: Blob): Promise<void> {
  const bytes = new Uint8Array(await blob.slice(0, 4).arrayBuffer());
  if (
    bytes.length < 4 ||
    bytes[0] !== 0x50 ||
    bytes[1] !== 0x4b ||
    bytes[2] !== 0x03 ||
    bytes[3] !== 0x04
  ) {
    throw new Error('The file is not a valid EPUB archive.');
  }
}

function parseRelocateDetail(event: Event): FoliateRelocateDetail | null {
  if (!('detail' in event) || !isRecord(event.detail)) {
    return null;
  }
  const detail = event.detail;
  const rawToc = detail['tocItem'];
  const tocItem = isRecord(rawToc)
    ? {
        label: typeof rawToc['label'] === 'string' ? rawToc['label'] : undefined,
        href: typeof rawToc['href'] === 'string' ? rawToc['href'] : undefined,
      }
    : undefined;
  return {
    fraction: typeof detail['fraction'] === 'number' ? detail['fraction'] : undefined,
    cfi: typeof detail['cfi'] === 'string' ? detail['cfi'] : undefined,
    tocItem,
  };
}

function parseExternalLinkHref(event: Event): string | undefined {
  if (!('detail' in event) || !isRecord(event.detail)) {
    return undefined;
  }
  const href = event.detail['href'];
  return typeof href === 'string' ? href : undefined;
}

function attachViewListeners(
  viewEl: FoliateViewElement,
  onRelocate: (update: ReaderLocationUpdate) => void,
): () => void {
  const handleRelocate = (event: Event) => {
    const detail = parseRelocateDetail(event);
    if (!detail) {
      return;
    }
    const fraction =
      typeof detail.fraction === 'number' && Number.isFinite(detail.fraction)
        ? Math.min(1, Math.max(0, detail.fraction))
        : 0;
    onRelocate({
      cfi: typeof detail.cfi === 'string' ? detail.cfi : '',
      fraction,
      chapterLabel: detail.tocItem?.label?.trim() || null,
    });
  };

  const handleExternalLink = (event: Event) => {
    event.preventDefault();
    const href = parseExternalLinkHref(event);
    if (href && isSafeExternalHref(href)) {
      window.open(href, '_blank', 'noopener,noreferrer');
    }
  };

  viewEl.addEventListener('relocate', handleRelocate);
  viewEl.addEventListener('external-link', handleExternalLink);
  return () => {
    viewEl.removeEventListener('relocate', handleRelocate);
    viewEl.removeEventListener('external-link', handleExternalLink);
  };
}

export async function mountFoliateReader(
  container: HTMLElement,
  blob: Blob,
  initialCfi: string | null,
  prefs: ReaderPreferences,
  onRelocate: (update: ReaderLocationUpdate) => void,
): Promise<FoliateReaderHandle> {
  await assertZipEpubMagicBytes(blob);
  const foliateModule = await import('foliate-js/view.js');
  const file = new File([blob], 'book.epub', { type: 'application/epub+zip' });
  const book = await foliateModule.makeBook(file);
  attachEpubSanitizer(book);

  const viewEl = document.createElement('foliate-view');
  if (!isFoliateView(viewEl)) {
    throw new Error('Could not initialize embedded EPUB view.');
  }

  viewEl.className = 'reader-foliate-view';
  container.replaceChildren(viewEl);
  const detachListeners = attachViewListeners(viewEl, onRelocate);

  await viewEl.open(book);
  viewEl.renderer?.setStyles?.(buildReaderStylesCss(prefs));
  await viewEl.init({
    lastLocation: initialCfi || undefined,
    showTextStart: !initialCfi,
  });

  return {
    toc: book.toc ?? [],
    bookTitle: extractBookTitle(book),
    next: () => viewEl.next(),
    prev: () => viewEl.prev(),
    goTo: (href: string) => viewEl.goTo(href),
    applyPrefs: (nextPrefs: ReaderPreferences) => {
      viewEl.renderer?.setStyles?.(buildReaderStylesCss(nextPrefs));
    },
    destroy: () => {
      detachListeners();
      try {
        viewEl.close();
      } catch {
        // Ignore teardown errors if view closed early.
      }
      book.destroy?.();
      container.replaceChildren();
    },
  };
}
