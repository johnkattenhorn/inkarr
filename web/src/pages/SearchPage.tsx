import { useQuery } from '@tanstack/react-query';
import { searchBooks } from '../api/client.ts';
import { BookCard } from '../components/BookCard.tsx';

type SearchPageProps = {
  readonly query: string;
  readonly genre: string;
};

export function SearchPage({ query, genre }: SearchPageProps) {
  const searchQuery = useQuery({
    queryKey: ['catalog', 'search', query, genre],
    queryFn: ({ signal }) => searchBooks(query, genre || null, signal),
    enabled: query.trim().length > 0 || genre.trim().length > 0,
  });

  return (
    <div className="stack-lg">
      <div className="discover-header">
        <h1>{query ? `Results for “${query}”` : genre ? `Genre: ${genre}` : 'Search eBooks'}</h1>
        {genre && (
          <a href={query ? `#/search?q=${encodeURIComponent(query)}` : '#/'} className="badge">
            {genre} ×
          </a>
        )}
      </div>

      {!query && !genre ? (
        <p className="muted">Type a book title, author, or ISBN in the search bar above.</p>
      ) : searchQuery.isPending ? (
        <div className="book-grid">
          {[0, 1, 2, 3, 4, 5, 6, 7].map((c) => (
            <div key={c} className="skel skel-card" />
          ))}
        </div>
      ) : !searchQuery.data?.ok ? (
        <div className="alert-error" role="alert">
          Search failed: {searchQuery.data?.error.message ?? 'Unknown error'}
        </div>
      ) : searchQuery.data.data.items.length === 0 ? (
        <p className="muted">No matching eBooks found.</p>
      ) : (
        <div className="book-grid">
          {searchQuery.data.data.items.map((book) => (
            <BookCard key={book.ref} book={book} />
          ))}
        </div>
      )}
    </div>
  );
}
