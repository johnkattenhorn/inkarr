import { useQuery } from '@tanstack/react-query';
import { fetchBookDetail } from '../api/client.ts';

type BookDetailPageProps = {
  readonly bookRef: string;
};

export function BookDetailPage({ bookRef }: BookDetailPageProps) {
  const detailQuery = useQuery({
    queryKey: ['catalog', 'book', bookRef],
    queryFn: ({ signal }) => fetchBookDetail(bookRef, signal),
    staleTime: 5 * 60_000,
  });

  if (detailQuery.isPending) {
    return (
      <div className="detail-hero">
        <div className="detail-inner">
          <div className="skel detail-cover-skel" />
          <div className="stack">
            <div className="skel skel-heading" />
            <div className="skel skel-line" />
          </div>
        </div>
      </div>
    );
  }

  const res = detailQuery.data;
  if (!res?.ok) {
    return (
      <div className="alert-error" role="alert">
        Could not load book details: {res?.error.message ?? 'Book not found'}
      </div>
    );
  }

  const book = res.data.book;
  const cover = book.coverUrl ?? book.coverSmallUrl ?? '/cover-placeholder.svg';

  return (
    <div className="stack-lg">
      <section className="detail-hero">
        {book.coverUrl && (
          <div className="detail-bg" style={{ backgroundImage: `url("${book.coverUrl}")` }} />
        )}
        <div className="detail-inner">
          <img
            src={cover}
            alt={book.title}
            className="detail-cover"
            onError={(e) => {
              e.currentTarget.src = '/cover-placeholder.svg';
            }}
          />
          <div className="detail-info stack">
            <div className="row-actions">
              <span className="badge">{book.provider}</span>
              {book.language && <span className="badge">{book.language.toUpperCase()}</span>}
              {book.status && <span className="badge badge-ok">{book.status.state}</span>}
            </div>

            <h1>{book.title}</h1>
            {book.subtitle && <div className="detail-subtitle">{book.subtitle}</div>}

            <div className="detail-facts">
              {book.authors.length > 0 && (
                <span>
                  <strong>By </strong>
                  {book.authors.map((author, idx) => (
                    <span key={author}>
                      {idx > 0 ? ', ' : ''}
                      <a href={`#/list?kind=author&name=${encodeURIComponent(author)}`}>{author}</a>
                    </span>
                  ))}
                </span>
              )}
              {book.pages ? <span>{book.pages} pages</span> : null}
              {book.releaseDate && <span>{book.releaseDate.slice(0, 4)}</span>}
              {book.rating ? <span>★ {book.rating.toFixed(1)}</span> : null}
            </div>

            <div className="row-actions">
              <button type="button" className="btn btn-primary" disabled>
                Request eBook (Milestone 3)
              </button>
              {book.sourceUrl && (
                <a href={book.sourceUrl} target="_blank" rel="noreferrer" className="btn btn-ghost">
                  View on {book.provider}
                </a>
              )}
            </div>
          </div>
        </div>
      </section>

      <div className="detail-grid">
        <section className="card stack">
          <h2>Description</h2>
          <p className="detail-desc">
            {book.description ?? 'No description available from the catalog provider.'}
          </p>
        </section>

        <section className="card kv">
          {book.series.length > 0 && (
            <>
              <div className="muted">Series</div>
              <div>
                {book.series.map((s, i) => (
                  <span key={s.title}>
                    {i > 0 ? ', ' : ''}
                    <a href={`#/list?kind=series&name=${encodeURIComponent(s.title)}`}>{s.title}</a>
                    {s.sequence ? ` #${s.sequence}` : ''}
                  </span>
                ))}
              </div>
            </>
          )}
          <div className="muted">Catalog ID</div>
          <div>
            <code>{book.ref}</code>
          </div>
          {book.isbn13 && (
            <>
              <div className="muted">ISBN-13</div>
              <div>{book.isbn13}</div>
            </>
          )}
          {book.isbn10 && (
            <>
              <div className="muted">ISBN-10</div>
              <div>{book.isbn10}</div>
            </>
          )}
          {book.publisher && (
            <>
              <div className="muted">Publisher</div>
              <div>{book.publisher}</div>
            </>
          )}
          {book.genres.length > 0 && (
            <>
              <div className="muted">Genres</div>
              <div className="row-actions">
                {book.genres.map((g) => (
                  <a
                    key={g}
                    href={`#/list?kind=genre&name=${encodeURIComponent(g)}`}
                    className="badge"
                  >
                    {g}
                  </a>
                ))}
              </div>
            </>
          )}
        </section>
      </div>
    </div>
  );
}
