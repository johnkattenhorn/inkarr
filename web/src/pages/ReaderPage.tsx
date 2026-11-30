import { useCallback, useEffect, useRef, useState } from 'react';
import type { FoliateTocItem } from 'foliate-js/view.js';
import { fetchBookDetail, fetchReadingProgress, saveReadingProgress } from '../api/client.ts';
import {
  mountFoliateReader,
  type FoliateReaderHandle,
  type ReaderLocationUpdate,
} from '../reader/foliateHost.ts';
import {
  getOfflineBookBlob,
  isBookSavedOffline,
  loadLocalProgress,
  loadReaderPrefs,
  removeOfflineBook,
  saveBookOffline,
  saveLocalProgress,
  saveReaderPrefs,
  supportsOfflineCache,
  type ReaderPreferences,
  type ReaderTheme,
} from '../reader/offlineBooks.ts';

type BookMeta = {
  readonly title: string;
  readonly primaryAuthor: string;
  readonly coverImage: string | null;
};

const DEFAULT_BOOK_META: BookMeta = { title: 'eBook', primaryAuthor: '', coverImage: null };

function renderTocItems(
  items: readonly FoliateTocItem[],
  onSelect: (href: string) => void,
  depth = 0,
): React.ReactNode {
  return items.map((item) => (
    <li key={`${item.href}-${item.label}`}>
      <button
        type="button"
        className="reader-toc-item"
        style={{ paddingLeft: `${String(12 + depth * 14)}px` }}
        onClick={() => onSelect(item.href)}
      >
        {item.label}
      </button>
      {item.subitems && item.subitems.length > 0 && (
        <ul className="reader-toc-list">{renderTocItems(item.subitems, onSelect, depth + 1)}</ul>
      )}
    </li>
  ));
}

function ReaderTocDrawer({
  items,
  onSelect,
  onClose,
}: {
  readonly items: readonly FoliateTocItem[];
  readonly onSelect: (href: string) => void;
  readonly onClose: () => void;
}) {
  return (
    <aside className="reader-drawer" aria-label="Table of Contents">
      <div className="reader-drawer-head">
        <h2>Contents</h2>
        <button type="button" className="btn btn-ghost" onClick={onClose}>
          Close
        </button>
      </div>
      {items.length === 0 ? (
        <p className="muted small">No table of contents available for this eBook.</p>
      ) : (
        <ul className="reader-toc-list">{renderTocItems(items, onSelect)}</ul>
      )}
    </aside>
  );
}

function ReaderSettingsDrawer({
  prefs,
  offlineSupported,
  savedOffline,
  offlineBusy,
  onUpdatePrefs,
  onToggleOffline,
  onClose,
}: {
  readonly prefs: ReaderPreferences;
  readonly offlineSupported: boolean;
  readonly savedOffline: boolean;
  readonly offlineBusy: boolean;
  readonly onUpdatePrefs: (next: ReaderPreferences) => void;
  readonly onToggleOffline: () => void;
  readonly onClose: () => void;
}) {
  const themes: readonly { id: ReaderTheme; label: string }[] = [
    { id: 'light', label: 'Light' },
    { id: 'sepia', label: 'Sepia' },
    { id: 'dark', label: 'Dark' },
  ];

  return (
    <aside className="reader-drawer" aria-label="Reader Settings">
      <div className="reader-drawer-head">
        <h2>Appearance</h2>
        <button type="button" className="btn btn-ghost" onClick={onClose}>
          Close
        </button>
      </div>

      <div className="stack">
        <div>
          <div className="muted small">Theme</div>
          <div className="row-actions" role="group" aria-label="Theme">
            {themes.map((t) => (
              <button
                key={t.id}
                type="button"
                className={prefs.theme === t.id ? 'btn btn-primary' : 'btn btn-ghost'}
                aria-pressed={prefs.theme === t.id}
                onClick={() => onUpdatePrefs({ ...prefs, theme: t.id })}
              >
                {t.label}
              </button>
            ))}
          </div>
        </div>

        <div>
          <div className="muted small">Font size ({prefs.fontSize}%)</div>
          <div className="row-actions">
            <button
              type="button"
              className="btn btn-ghost"
              aria-label="Decrease font size"
              onClick={() =>
                onUpdatePrefs({ ...prefs, fontSize: Math.max(85, prefs.fontSize - 10) })
              }
            >
              A−
            </button>
            <button
              type="button"
              className="btn btn-ghost"
              aria-label="Increase font size"
              onClick={() =>
                onUpdatePrefs({ ...prefs, fontSize: Math.min(150, prefs.fontSize + 10) })
              }
            >
              A+
            </button>
          </div>
        </div>

        <div>
          <div className="muted small">Line spacing ({prefs.lineHeight.toFixed(2)})</div>
          <div className="row-actions">
            <button
              type="button"
              className="btn btn-ghost"
              aria-label="Tighter line spacing"
              onClick={() =>
                onUpdatePrefs({
                  ...prefs,
                  lineHeight: Math.max(1.3, Number((prefs.lineHeight - 0.15).toFixed(2))),
                })
              }
            >
              Tighter
            </button>
            <button
              type="button"
              className="btn btn-ghost"
              aria-label="Wider line spacing"
              onClick={() =>
                onUpdatePrefs({
                  ...prefs,
                  lineHeight: Math.min(2.0, Number((prefs.lineHeight + 0.15).toFixed(2))),
                })
              }
            >
              Wider
            </button>
          </div>
        </div>

        {offlineSupported && (
          <div className="reader-offline-box">
            <div className="muted small">Offline reading</div>
            <button
              type="button"
              className={savedOffline ? 'btn btn-ghost' : 'btn btn-primary'}
              disabled={offlineBusy}
              onClick={onToggleOffline}
            >
              {offlineBusy
                ? 'Updating offline cache…'
                : savedOffline
                  ? 'Remove Offline Copy'
                  : 'Save Offline'}
            </button>
          </div>
        )}
      </div>
    </aside>
  );
}

async function resolveInitialReaderState(
  bookRef: string,
  signal: AbortSignal,
): Promise<{ meta: BookMeta; initialCfi: string | null; blob: Blob; fromCache: boolean }> {
  const localProg = loadLocalProgress(bookRef);
  const [detailRes, serverProgRes, cachedBlob] = await Promise.all([
    fetchBookDetail(bookRef, signal).catch(() => null),
    fetchReadingProgress(bookRef, signal).catch(() => null),
    getOfflineBookBlob(bookRef),
  ]);

  const book = detailRes?.ok ? detailRes.data.book : null;
  const serverProg = serverProgRes?.ok ? serverProgRes.data.progress : null;

  const meta: BookMeta = {
    title: book?.title ?? serverProg?.title ?? localProg?.title ?? 'eBook',
    primaryAuthor: book?.authors[0] ?? serverProg?.primaryAuthor ?? localProg?.primaryAuthor ?? '',
    coverImage:
      book?.coverUrl ??
      book?.coverSmallUrl ??
      serverProg?.coverImage ??
      localProg?.coverImage ??
      null,
  };

  let initialCfi: string | null = null;
  if (serverProg && localProg) {
    initialCfi =
      Date.parse(localProg.updatedAt) > Date.parse(serverProg.updatedAt)
        ? localProg.cfi
        : serverProg.cfi;
  } else {
    initialCfi = serverProg?.cfi ?? localProg?.cfi ?? null;
  }

  if (cachedBlob) {
    return { meta, initialCfi, blob: cachedBlob, fromCache: true };
  }

  const fileUrl = `/api/reader/books/${encodeURIComponent(bookRef)}/file`;
  const resp = await fetch(fileUrl, { credentials: 'include', signal });
  if (!resp.ok) {
    let message = 'Could not load EPUB file for reading.';
    try {
      const problem: unknown = await resp.json();
      if (
        typeof problem === 'object' &&
        problem !== null &&
        'detail' in problem &&
        typeof problem.detail === 'string'
      ) {
        message = problem.detail;
      }
    } catch {
      // Keep fallback message when body is not JSON.
    }
    throw new Error(message);
  }

  const blob = await resp.blob();
  return { meta, initialCfi, blob, fromCache: false };
}

function persistReaderProgress(bookRef: string, meta: BookMeta, loc: ReaderLocationUpdate): void {
  saveLocalProgress({
    bookKey: bookRef,
    bookRef,
    title: meta.title,
    primaryAuthor: meta.primaryAuthor,
    coverImage: meta.coverImage,
    cfi: loc.cfi,
    fraction: loc.fraction,
    chapterLabel: loc.chapterLabel,
    updatedAt: new Date().toISOString(),
  });
  void saveReadingProgress(bookRef, {
    bookRef,
    title: meta.title,
    primaryAuthor: meta.primaryAuthor,
    coverImage: meta.coverImage,
    cfi: loc.cfi,
    fraction: loc.fraction,
    chapterLabel: loc.chapterLabel,
  });
}

function useReaderSession(bookRef: string, stageRef: React.RefObject<HTMLDivElement | null>) {
  const handleRef = useRef<FoliateReaderHandle | null>(null);
  const blobRef = useRef<Blob | null>(null);
  const metaRef = useRef<BookMeta>(DEFAULT_BOOK_META);
  const latestLocationRef = useRef<ReaderLocationUpdate | null>(null);
  const syncTimerRef = useRef<number | null>(null);

  const [meta, setMeta] = useState<BookMeta>(DEFAULT_BOOK_META);
  const [toc, setToc] = useState<readonly FoliateTocItem[]>([]);
  const [chapterLabel, setChapterLabel] = useState<string | null>(null);
  const [fraction, setFraction] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [savedOffline, setSavedOffline] = useState(false);
  const [offlineBusy, setOfflineBusy] = useState(false);

  const flushProgress = useCallback(
    (loc: ReaderLocationUpdate) => persistReaderProgress(bookRef, metaRef.current, loc),
    [bookRef],
  );

  const scheduleProgressSync = useCallback(
    (loc: ReaderLocationUpdate) => {
      latestLocationRef.current = loc;
      setFraction(loc.fraction);
      setChapterLabel(loc.chapterLabel);
      if (syncTimerRef.current !== null) {
        window.clearTimeout(syncTimerRef.current);
      }
      syncTimerRef.current = window.setTimeout(() => {
        syncTimerRef.current = null;
        if (latestLocationRef.current) {
          flushProgress(latestLocationRef.current);
        }
      }, 1500);
    },
    [flushProgress],
  );

  useEffect(() => {
    const controller = new AbortController();
    let active = true;

    async function loadBook() {
      setLoading(true);
      setError(null);
      try {
        const {
          meta: loadedMeta,
          initialCfi,
          blob,
          fromCache,
        } = await resolveInitialReaderState(bookRef, controller.signal);
        if (!active) {
          return;
        }
        metaRef.current = loadedMeta;
        blobRef.current = blob;
        setMeta(loadedMeta);
        setSavedOffline(fromCache || (await isBookSavedOffline(bookRef)));

        const container = stageRef.current;
        if (!container) {
          return;
        }
        const reader = await mountFoliateReader(
          container,
          blob,
          initialCfi,
          loadReaderPrefs(),
          scheduleProgressSync,
        );
        if (!active) {
          reader.destroy();
          return;
        }
        handleRef.current = reader;
        setToc(reader.toc);
        setLoading(false);
      } catch (err) {
        if (!active || controller.signal.aborted) {
          return;
        }
        setError(err instanceof Error ? err.message : 'Unable to open eBook.');
        setLoading(false);
      }
    }

    void loadBook();

    const onVisibilityChange = () => {
      if (document.visibilityState === 'hidden' && latestLocationRef.current) {
        flushProgress(latestLocationRef.current);
      }
    };
    document.addEventListener('visibilitychange', onVisibilityChange);

    return () => {
      active = false;
      controller.abort();
      document.removeEventListener('visibilitychange', onVisibilityChange);
      if (syncTimerRef.current !== null) {
        window.clearTimeout(syncTimerRef.current);
        syncTimerRef.current = null;
      }
      if (latestLocationRef.current) {
        flushProgress(latestLocationRef.current);
      }
      handleRef.current?.destroy();
      handleRef.current = null;
    };
  }, [bookRef, flushProgress, scheduleProgressSync, stageRef]);

  const next = useCallback(() => {
    void handleRef.current?.next();
  }, []);
  const prev = useCallback(() => {
    void handleRef.current?.prev();
  }, []);
  const goTo = useCallback((href: string) => {
    void handleRef.current?.goTo(href);
  }, []);
  const applyPrefs = useCallback((nextPrefs: ReaderPreferences) => {
    handleRef.current?.applyPrefs(nextPrefs);
  }, []);

  const toggleOffline = useCallback(async () => {
    setOfflineBusy(true);
    try {
      if (savedOffline) {
        await removeOfflineBook(bookRef);
        setSavedOffline(false);
      } else if (blobRef.current) {
        const ok = await saveBookOffline(bookRef, blobRef.current);
        setSavedOffline(ok);
      }
    } finally {
      setOfflineBusy(false);
    }
  }, [bookRef, savedOffline]);

  return {
    meta,
    toc,
    chapterLabel,
    fraction,
    loading,
    error,
    savedOffline,
    offlineBusy,
    next,
    prev,
    goTo,
    applyPrefs,
    toggleOffline,
  };
}

function ReaderTopBar({
  backHref,
  title,
  chapterLabel,
  onToggleToc,
  onToggleSettings,
}: {
  readonly backHref: string;
  readonly title: string;
  readonly chapterLabel: string | null;
  readonly onToggleToc: () => void;
  readonly onToggleSettings: () => void;
}) {
  return (
    <header className="reader-topbar">
      <a href={backHref} className="btn btn-ghost">
        ← Back
      </a>
      <div className="reader-title-block">
        <strong className="reader-title">{title}</strong>
        {chapterLabel && <span className="muted small reader-chapter">{chapterLabel}</span>}
      </div>
      <div className="row-actions">
        <button type="button" className="btn btn-ghost" onClick={onToggleToc}>
          Contents
        </button>
        <button type="button" className="btn btn-ghost" onClick={onToggleSettings}>
          Appearance
        </button>
      </div>
    </header>
  );
}

export function ReaderPage({ bookRef }: { readonly bookRef: string }) {
  const stageRef = useRef<HTMLDivElement | null>(null);
  const touchStartXRef = useRef<number | null>(null);
  const {
    meta,
    toc,
    chapterLabel,
    fraction,
    loading,
    error,
    savedOffline,
    offlineBusy,
    next,
    prev,
    goTo,
    applyPrefs,
    toggleOffline,
  } = useReaderSession(bookRef, stageRef);

  const [prefs, setPrefs] = useState<ReaderPreferences>(() => loadReaderPrefs());
  const [chromeVisible, setChromeVisible] = useState(true);
  const [drawer, setDrawer] = useState<'none' | 'toc' | 'settings'>('none');

  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'ArrowRight' || event.key === 'PageDown') {
        next();
      } else if (event.key === 'ArrowLeft' || event.key === 'PageUp') {
        prev();
      } else if (event.key === 'Escape') {
        setDrawer('none');
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [next, prev]);

  function handleUpdatePrefs(nextPrefs: ReaderPreferences) {
    setPrefs(nextPrefs);
    saveReaderPrefs(nextPrefs);
    applyPrefs(nextPrefs);
  }

  function handleTouchEnd(event: React.TouchEvent<HTMLDivElement>) {
    const startX = touchStartXRef.current;
    const endX = event.changedTouches[0]?.clientX ?? null;
    touchStartXRef.current = null;
    if (startX === null || endX === null) {
      return;
    }
    if (endX - startX <= -45) next();
    else if (endX - startX >= 45) prev();
  }

  const pct = Math.round(fraction * 100);
  const backHref = `#/book/${encodeURIComponent(bookRef)}`;

  return (
    <div className={`reader-shell reader-theme-${prefs.theme}`}>
      {chromeVisible && (
        <ReaderTopBar
          backHref={backHref}
          title={meta.title}
          chapterLabel={chapterLabel}
          onToggleToc={() => setDrawer((d) => (d === 'toc' ? 'none' : 'toc'))}
          onToggleSettings={() => setDrawer((d) => (d === 'settings' ? 'none' : 'settings'))}
        />
      )}

      <div
        className="reader-stage-wrap"
        onTouchStart={(e) => {
          touchStartXRef.current = e.touches[0]?.clientX ?? null;
        }}
        onTouchEnd={handleTouchEnd}
      >
        {loading && (
          <div className="reader-overlay-msg" role="status">
            <span className="spinner" aria-hidden="true" /> Loading eBook…
          </div>
        )}
        {error && (
          <div className="reader-overlay-msg">
            <div className="alert-error" role="alert">
              {error}
            </div>
            <a href={backHref} className="btn btn-primary">
              Back to Book
            </a>
          </div>
        )}

        <div ref={stageRef} className="reader-stage" />

        {!loading && !error && (
          <>
            <button
              type="button"
              className="reader-tap-zone reader-tap-left"
              aria-label="Previous page"
              onClick={prev}
            />
            <button
              type="button"
              className="reader-tap-zone reader-tap-center"
              aria-label="Toggle reader controls"
              onClick={() => {
                setDrawer('none');
                setChromeVisible((v) => !v);
              }}
            />
            <button
              type="button"
              className="reader-tap-zone reader-tap-right"
              aria-label="Next page"
              onClick={next}
            />
          </>
        )}

        {drawer === 'toc' && (
          <ReaderTocDrawer
            items={toc}
            onSelect={(href) => {
              setDrawer('none');
              goTo(href);
            }}
            onClose={() => setDrawer('none')}
          />
        )}

        {drawer === 'settings' && (
          <ReaderSettingsDrawer
            prefs={prefs}
            offlineSupported={supportsOfflineCache()}
            savedOffline={savedOffline}
            offlineBusy={offlineBusy}
            onUpdatePrefs={handleUpdatePrefs}
            onToggleOffline={() => void toggleOffline()}
            onClose={() => setDrawer('none')}
          />
        )}
      </div>

      {chromeVisible && !error && (
        <footer className="reader-bottombar">
          <button type="button" className="btn btn-ghost" onClick={prev}>
            ← Prev
          </button>
          <span className="muted small" aria-live="polite">
            {pct}%{savedOffline ? ' · Offline' : ''}
          </span>
          <button type="button" className="btn btn-ghost" onClick={next}>
            Next →
          </button>
        </footer>
      )}
    </div>
  );
}

export default ReaderPage;
