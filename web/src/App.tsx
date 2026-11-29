import { useEffect, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { fetchSystemStatus, logoutSession } from './api/client.ts';
import { InvitePage } from './pages/InvitePage.tsx';
import { LoginPage } from './pages/LoginPage.tsx';
import { SettingsPage } from './pages/SettingsPage.tsx';
import { SetupPage } from './pages/SetupPage.tsx';
import { UsersPage } from './pages/UsersPage.tsx';

function readRoute(): string {
  return window.location.hash.replace(/^#/, '') || '/';
}

export function App() {
  const queryClient = useQueryClient();
  const [route, setRoute] = useState(readRoute);

  useEffect(() => {
    const onHash = () => setRoute(readRoute());
    window.addEventListener('hashchange', onHash);
    return () => window.removeEventListener('hashchange', onHash);
  }, []);

  const statusQuery = useQuery({
    queryKey: ['system', 'status'],
    queryFn: ({ signal }) => fetchSystemStatus(signal),
  });

  const refreshStatus = () =>
    void queryClient.invalidateQueries({ queryKey: ['system', 'status'] });

  async function handleSignOut() {
    await logoutSession();
    try {
      sessionStorage.setItem('inkarr_signed_out', '1');
    } catch {
      // Ignore storage failures in private browsing.
    }
    window.location.hash = '#/';
    refreshStatus();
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
  const activeNav = route.startsWith('/users')
    ? 'users'
    : route.startsWith('/settings')
      ? 'settings'
      : 'discover';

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
        <footer className="sidebar-footer">
          <div className="user-chip">
            <div>
              <strong>{user.username}</strong>
              <div className="muted small">{user.role}</div>
            </div>
            <button type="button" className="btn btn-ghost" onClick={() => void handleSignOut()}>
              Sign out
            </button>
          </div>
          <span>v{status.version}</span>
          <a href="https://github.com/BlugDeg/Spokarr" target="_blank" rel="noreferrer">
            Inspired by Spokarr
          </a>
        </footer>
      </aside>

      <main className="main">
        {activeNav === 'users' && user.isAdmin ? (
          <UsersPage />
        ) : activeNav === 'settings' && user.isAdmin ? (
          <SettingsPage />
        ) : (
          <section className="hero-card">
            <div className="pill">Signed in as {user.username}</div>
            <h1>Discover &amp; request eBooks</h1>
            <p>
              Auth, sessions, invite links, RBAC, and OIDC SSO are live. Next up in Milestone 2:
              Hardcover + Open Library / Google Books discovery and search.
            </p>
            <div className="status-panel" role="status">
              Backend connected · <strong>v{status.version}</strong> · {status.requestCount}{' '}
              requests
            </div>
          </section>
        )}
      </main>
    </div>
  );
}
