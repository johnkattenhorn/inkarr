import { lazy, Suspense, useEffect, useRef, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { fetchSystemStatus, logoutSession, type UserSummary } from './api/client.ts';
import { clearAllOfflineReaderData } from './reader/offlineBooks.ts';
import { BookDetailPage } from './pages/BookDetailPage.tsx';
import { DiscoverPage } from './pages/DiscoverPage.tsx';
import { FollowsPage } from './pages/FollowsPage.tsx';
import { InvitePage } from './pages/InvitePage.tsx';
import { ListPage } from './pages/ListPage.tsx';
import { LoginPage } from './pages/LoginPage.tsx';
import { ProfilePage } from './pages/ProfilePage.tsx';
import { ReadingListPage } from './pages/ReadingListPage.tsx';
import { RequestsPage } from './pages/RequestsPage.tsx';
import { SearchPage } from './pages/SearchPage.tsx';
import { SettingsPage } from './pages/SettingsPage.tsx';
import { SetupPage } from './pages/SetupPage.tsx';
import { UsersPage } from './pages/UsersPage.tsx';

const LazyReaderPage = lazy(() => import('./pages/ReaderPage.tsx'));

function safeDecodeUriComponent(raw: string): string {
  try {
    return decodeURIComponent(raw);
  } catch {
    return raw;
  }
}

function readRoute(): string {
  return window.location.hash.replace(/^#/, '') || '/';
}

function renderAuthenticatedView(route: string, user: UserSummary) {
  const [pathPart = '/', queryPart = ''] = route.split('?');
  const params = new URLSearchParams(queryPart);

  const bookMatch = /^\/book\/(.+)$/.exec(pathPart);
  if (bookMatch?.[1]) {
    return <BookDetailPage bookRef={safeDecodeUriComponent(bookMatch[1])} user={user} />;
  }
  if (pathPart === '/search') {
    return <SearchPage query={params.get('q') ?? ''} genre={params.get('genre') ?? ''} />;
  }
  if (pathPart === '/list') {
    return <ListPage kind={params.get('kind') ?? 'popular'} name={params.get('name') ?? ''} />;
  }
  if (pathPart.startsWith('/requests')) {
    return <RequestsPage user={user} />;
  }
  if (pathPart.startsWith('/follows')) {
    return <FollowsPage />;
  }
  if (pathPart.startsWith('/reading-list')) {
    return <ReadingListPage user={user} />;
  }
  if (pathPart.startsWith('/profile')) {
    return <ProfilePage />;
  }
  if (pathPart.startsWith('/users') && user.isAdmin) {
    return <UsersPage />;
  }
  if (pathPart.startsWith('/settings') && user.isAdmin) {
    return <SettingsPage />;
  }
  return <DiscoverPage />;
}

function getActiveNav(route: string): string {
  if (route.startsWith('/requests')) return 'requests';
  if (route.startsWith('/follows')) return 'follows';
  if (route.startsWith('/reading-list')) return 'reading-list';
  if (route.startsWith('/profile')) return 'profile';
  if (route.startsWith('/users')) return 'users';
  if (route.startsWith('/settings')) return 'settings';
  if (route.startsWith('/search')) return 'search';
  return 'discover';
}

function SidebarFooter({
  user,
  version,
  onSignOut,
}: {
  readonly user: UserSummary;
  readonly version: string;
  readonly onSignOut: () => void;
}) {
  return (
    <footer className="sidebar-footer">
      <div className="user-chip">
        <div>
          <strong>{user.username}</strong>
          <div className="muted small">{user.role}</div>
        </div>
        <button type="button" className="btn btn-ghost" onClick={onSignOut}>
          Sign out
        </button>
      </div>
      <span>v{version}</span>
      <a href="https://github.com/BlugDeg/Spokarr" target="_blank" rel="noreferrer">
        Inspired by Spokarr
      </a>
    </footer>
  );
}

export function App() {
  const queryClient = useQueryClient();
  const prevUserIdRef = useRef<string | null>(null);
  const [route, setRoute] = useState(readRoute);
  const [searchInput, setSearchInput] = useState('');

  useEffect(() => {
    const onHash = () => setRoute(readRoute());
    window.addEventListener('hashchange', onHash);
    return () => window.removeEventListener('hashchange', onHash);
  }, []);

  const statusQuery = useQuery({
    queryKey: ['system', 'status'],
    queryFn: ({ signal }) => fetchSystemStatus(signal),
  });

  const currentUserId = statusQuery.data?.ok ? (statusQuery.data.data.user?.id ?? null) : null;
  useEffect(() => {
    if (currentUserId === null) return;
    if (prevUserIdRef.current !== null && prevUserIdRef.current !== currentUserId) {
      queryClient.removeQueries({ predicate: (q) => q.queryKey[0] !== 'system' });
    }
    prevUserIdRef.current = currentUserId;
  }, [currentUserId, queryClient]);

  const refreshStatus = () =>
    void queryClient.invalidateQueries({ queryKey: ['system', 'status'] });

  async function handleSignOut() {
    await logoutSession();
    await clearAllOfflineReaderData();
    queryClient.removeQueries({ predicate: (q) => q.queryKey[0] !== 'system' });
    try {
      sessionStorage.setItem('inkarr_signed_out', '1');
    } catch {
      // Ignore storage failures in private browsing.
    }
    window.location.hash = '#/';
    await statusQuery.refetch();
  }

  function handleSearchSubmit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const trimmed = searchInput.trim();
    if (trimmed) {
      window.location.hash = `#/search?q=${encodeURIComponent(trimmed)}`;
    }
  }

  if (statusQuery.isPending) {
    return (
      <div className="auth-layout">
        <p className="muted">Loading Inkarr…</p>
      </div>
    );
  }

  const result = statusQuery.data;
  if (!result?.ok) {
    return (
      <div className="auth-layout">
        <div className="auth-card">
          <h1>Inkarr unavailable</h1>
          <p className="status-error">{result?.error.message ?? 'Cannot reach backend.'}</p>
        </div>
      </div>
    );
  }

  const status = result.data;
  const inviteMatch = /^\/invite\/([a-f0-9]{48})$/i.exec(route);
  if (!status.user) {
    if (status.setupRequired) {
      return <SetupPage onAuthenticated={refreshStatus} />;
    }
    if (inviteMatch?.[1]) {
      return <InvitePage token={inviteMatch[1]} onAuthenticated={refreshStatus} />;
    }
    const ssoError = new URLSearchParams(window.location.search).get('sso_error');
    return <LoginPage sso={status.sso} ssoError={ssoError} onAuthenticated={refreshStatus} />;
  }

  const user = status.user;
  const [routePath = '/'] = route.split('?');
  const readMatch = /^\/read\/(.+)$/.exec(routePath);
  if (readMatch?.[1]) {
    const targetBookRef = safeDecodeUriComponent(readMatch[1]);
    return (
      <Suspense
        fallback={
          <div className="auth-layout">
            <p className="muted">Loading Inkarr Reader…</p>
          </div>
        }
      >
        <LazyReaderPage bookRef={targetBookRef} userId={user.id} />
      </Suspense>
    );
  }

  const activeNav = getActiveNav(route);

  return (
    <div className="shell">
      <aside className="sidebar">
        <div className="brand">
          <img src="/logo.svg" alt="" width={32} height={32} />
          <span>Inkarr</span>
        </div>
        <nav className="nav" aria-label="Main">
          <a href="#/" className={activeNav === 'discover' ? 'nav-item active' : 'nav-item'}>
            Discover
          </a>
          <a href="#/search" className={activeNav === 'search' ? 'nav-item active' : 'nav-item'}>
            Search
          </a>
          <a
            href="#/requests"
            className={activeNav === 'requests' ? 'nav-item active' : 'nav-item'}
          >
            Requests {status.requestCount > 0 ? `(${String(status.requestCount)})` : ''}
          </a>
          <a href="#/follows" className={activeNav === 'follows' ? 'nav-item active' : 'nav-item'}>
            Follows
          </a>
          <a
            href="#/reading-list"
            className={activeNav === 'reading-list' ? 'nav-item active' : 'nav-item'}
          >
            Reading List
          </a>
          <a href="#/profile" className={activeNav === 'profile' ? 'nav-item active' : 'nav-item'}>
            My Reader
          </a>
          {user.isAdmin && (
            <>
              <a href="#/users" className={activeNav === 'users' ? 'nav-item active' : 'nav-item'}>
                Users &amp; Invites
              </a>
              <a
                href="#/settings"
                className={activeNav === 'settings' ? 'nav-item active' : 'nav-item'}
              >
                Settings
              </a>
            </>
          )}
        </nav>
        <SidebarFooter
          user={user}
          version={status.version}
          onSignOut={() => void handleSignOut()}
        />
      </aside>

      <main className="main">
        <form className="topbar" onSubmit={handleSearchSubmit}>
          <input
            type="search"
            className="search-input"
            placeholder="Search eBooks, authors, ISBNs…"
            aria-label="Search eBooks"
            value={searchInput}
            onChange={(e) => setSearchInput(e.target.value)}
          />
        </form>
        {renderAuthenticatedView(route, user)}
      </main>
    </div>
  );
}
