import { useQuery } from '@tanstack/react-query';
import {
  fetchDiscoverRows,
  fetchReadingProgressList,
  type ReadingProgressItem,
} from '../api/client.ts';
import { BookCard } from '../components/BookCard.tsx';

function ContinueReadingRow({ items }: { readonly items: readonly ReadingProgressItem[] }) {
  if (items.length === 0) {
    return null;
  }

  return (
    <section className="stack" aria-label="Continue Reading">
      <div className="row-head">
        <h2>Continue Reading</h2>
      </div>
      <div className="book-row">
        {items.map((item) => {
          const pct = Math.min(100, Math.max(0, Math.round(item.fraction * 100)));
          const cover = item.coverImage ?? '/cover-placeholder.svg';
          return (
            <a
              key={item.bookKey}
              href={`#/read/${encodeURIComponent(item.bookRef)}`}
              className="book-card"
            >
              <div className="book-cover-wrap">
                <img
                  src={cover}
                  alt={item.title}
                  loading="lazy"
                  className="book-cover"
                  onError={(e) => {
                    e.currentTarget.src = '/cover-placeholder.svg';
                  }}
                />
                <span className="book-pill">{pct}%</span>
              </div>
              <div className="book-meta">
                <strong className="book-title">{item.title}</strong>
                {item.primaryAuthor && <span className="book-author">{item.primaryAuthor}</span>}
                {item.chapterLabel && <span className="book-year">{item.chapterLabel}</span>}
                <div className="continue-bar" aria-hidden="true">
                  <div className="continue-bar-fill" style={{ width: `${String(pct)}%` }} />
                </div>
              </div>
            </a>
          );
        })}
      </div>
    </section>
  );
}

export function DiscoverPage() {
  const discoverQuery = useQuery({
    queryKey: ['catalog', 'discover'],
    queryFn: ({ signal }) => fetchDiscoverRows(signal),
    staleTime: 5 * 60_000,
  });

  const progressQuery = useQuery({
    queryKey: ['reader', 'progress'],
    queryFn: ({ signal }) => fetchReadingProgressList(12, signal),
    staleTime: 30_000,
  });

  if (discoverQuery.isPending) {
    return (
      <div className="stack-lg">
        <div className="discover-header">
          <h1>Discover eBooks</h1>
          <span className="loading-banner" role="status" aria-live="polite">
            <span className="spinner" aria-hidden="true" />
            Loading catalog rows…
          </span>
        </div>
        {[0, 1].map((idx) => (
          <section key={idx} className="stack">
            <div className="skel skel-heading" />
            <div className="book-row">
              {[0, 1, 2, 3, 4, 5].map((c) => (
                <div key={c} className="skel skel-card" />
              ))}
            </div>
          </section>
        ))}
      </div>
    );
  }

  const res = discoverQuery.data;
  if (!res?.ok) {
    return (
      <div className="alert-error" role="alert">
        Could not load Discover rows: {res?.error.message ?? 'Unknown error'}
      </div>
    );
  }

  const continueItems = progressQuery.data?.ok ? progressQuery.data.data.items : [];

  return (
    <div className="stack-lg">
      <div className="discover-header">
        <h1>Discover eBooks</h1>
        <span className="badge">Catalog: {res.data.primaryProvider}</span>
      </div>

      <ContinueReadingRow items={continueItems} />

      {res.data.rows.map((row) => {
        const listHref = row.queryName
          ? `#/list?kind=${encodeURIComponent(row.kind)}&name=${encodeURIComponent(row.queryName)}`
          : `#/list?kind=${encodeURIComponent(row.kind)}`;
        return (
          <section key={row.id} className="stack">
            <div className="row-head">
              <h2>{row.title}</h2>
              <a href={listHref} className="row-more">
                See all →
              </a>
            </div>
            {row.error ? (
              <div className="muted small">Row unavailable: {row.error}</div>
            ) : row.items.length === 0 ? (
              <div className="muted small">No books found in this row.</div>
            ) : (
              <div className="book-row">
                {row.items.map((book) => (
                  <BookCard key={book.ref} book={book} />
                ))}
              </div>
            )}
          </section>
        );
      })}
    </div>
  );
}
