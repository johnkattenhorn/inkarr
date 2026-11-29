import { useQuery } from '@tanstack/react-query';
import { fetchBookList } from '../api/client.ts';
import { BookCard } from '../components/BookCard.tsx';

type ListPageProps = {
  readonly kind: string;
  readonly name: string;
};

export function ListPage({ kind, name }: ListPageProps) {
  const listQuery = useQuery({
    queryKey: ['catalog', 'list', kind, name],
    queryFn: ({ signal }) => fetchBookList(kind, name, signal),
    enabled: kind.length > 0,
  });

  const heading =
    kind === 'popular' ? 'Popular eBooks' : kind === 'new' ? 'New releases' : name || kind;

  return (
    <div className="stack-lg">
      <div className="discover-header">
        <h1>{heading}</h1>
        <span className="badge">{kind}</span>
      </div>

      {listQuery.isPending ? (
        <div className="book-grid">
          {[0, 1, 2, 3, 4, 5, 6, 7].map((c) => (
            <div key={c} className="skel skel-card" />
          ))}
        </div>
      ) : !listQuery.data?.ok ? (
        <div className="alert-error" role="alert">
          Could not load list: {listQuery.data?.error.message ?? 'Unknown error'}
        </div>
      ) : listQuery.data.data.items.length === 0 ? (
        <p className="muted">No books found.</p>
      ) : (
        <div className="book-grid">
          {listQuery.data.data.items.map((book) => (
            <BookCard key={book.ref} book={book} />
          ))}
        </div>
      )}
    </div>
  );
}
