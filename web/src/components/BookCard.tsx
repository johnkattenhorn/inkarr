import type { CatalogBook } from '../api/client.ts';

type BookCardProps = {
  readonly book: CatalogBook;
};

export function BookCard({ book }: BookCardProps) {
  const cover = book.coverSmallUrl ?? book.coverUrl ?? '/cover-placeholder.svg';
  const year = book.releaseDate ? book.releaseDate.slice(0, 4) : null;
  const author = book.authors[0] ?? 'Unknown author';

  return (
    <a href={`#/book/${encodeURIComponent(book.ref)}`} className="book-card">
      <div className="book-cover-wrap">
        <img
          src={cover}
          alt={book.title}
          className="book-cover"
          loading="lazy"
          onError={(e) => {
            e.currentTarget.src = '/cover-placeholder.svg';
          }}
        />
        {book.status && <span className="book-status">{book.status.state}</span>}
      </div>
      <div className="book-meta">
        <strong className="book-title">{book.title}</strong>
        <span className="book-author">{author}</span>
        {year && <span className="book-year">{year}</span>}
      </div>
    </a>
  );
}
