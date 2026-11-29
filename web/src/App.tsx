import { useQuery } from '@tanstack/react-query';
import { fetchSystemStatus } from './api/client.ts';

export function App() {
  const statusQuery = useQuery({
    queryKey: ['system', 'status'],
    queryFn: ({ signal }) => fetchSystemStatus(signal),
  });

  const statusResult = statusQuery.data;

  return (
    <div className="shell">
      <aside className="sidebar">
        <div className="brand">
          <img src="/logo.svg" alt="" width={32} height={32} />
          <span>Inkarr</span>
        </div>
        <nav className="nav" aria-label="Main">
          <a href="#discover" className="nav-item active">
            Discover
          </a>
          <a href="#requests" className="nav-item">
            Requests
          </a>
          <a href="#lists" className="nav-item">
            My Lists
          </a>
          <a href="#settings" className="nav-item">
            Settings
          </a>
        </nav>
        <footer className="sidebar-footer">
          <span>{statusResult?.ok ? `v${statusResult.data.version}` : 'v0.1.0'}</span>
          <a href="https://github.com/BlugDeg/Spokarr" target="_blank" rel="noreferrer">
            Inspired by Spokarr
          </a>
        </footer>
      </aside>

      <main className="main">
        <header className="topbar">
          <input
            type="search"
            className="search-input"
            placeholder="Search books, authors, ISBNs..."
            aria-label="Search books"
            disabled
          />
        </header>

        <section className="hero-card">
          <div className="pill">Milestone 0 · Foundation Ready</div>
          <h1>Request eBooks for your library</h1>
          <p>
            Inkarr connects Hardcover, Open Library, and Google Books to Chaptarr, Prowlarr,
            BookLore, and Audiobookshelf.
          </p>

          <div className="status-panel" role="status">
            {statusQuery.isPending ? (
              <span>Checking Inkarr backend…</span>
            ) : statusResult?.ok ? (
              <span>
                Backend connected · <strong>v{statusResult.data.version}</strong> ·{' '}
                {statusResult.data.setupRequired
                  ? 'First-run owner setup pending (Milestone 1)'
                  : 'Instance configured'}{' '}
                · {statusResult.data.requestCount} requests
              </span>
            ) : (
              <span className="status-error">
                Backend unreachable: {statusResult?.error.message ?? 'Unknown error'}
              </span>
            )}
          </div>
        </section>
      </main>
    </div>
  );
}
