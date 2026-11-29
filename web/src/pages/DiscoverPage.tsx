import { useQuery } from '@tanstack/react-query';
import { fetchDiscoverRows } from '../api/client.ts';
import { BookCard } from '../components/BookCard.tsx';

export function DiscoverPage() {
  const discoverQuery = useQuery({
    queryKey: ['catalog', 'discover'],
    queryFn: ({ signal }) => fetchDiscoverRows(signal),
    staleTime: 5 * 60_000,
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

  return (
    <div className="stack-lg">
      <div className="discover-header">
        <h1>Discover eBooks</h1>
        <span className="badge">Catalog: {res.data.primaryProvider}</span>
      </div>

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
