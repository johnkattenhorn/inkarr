import { useEffect, useState } from 'react';
import { loginWithPassword, type SystemStatus } from '../api/client.ts';

type LoginPageProps = {
  readonly sso: SystemStatus['sso'];
  readonly ssoError: string | null;
  readonly onAuthenticated: () => void;
};

export function LoginPage({ sso, ssoError, onAuthenticated }: LoginPageProps) {
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(!sso?.hidePasswordForm);
  const [error, setError] = useState<string | null>(ssoError);
  const [submitting, setSubmitting] = useState(false);

  useEffect(() => {
    if (!sso?.autoLaunch || ssoError) {
      return;
    }
    const params = new URLSearchParams(window.location.search);
    if (params.get('autoLaunch') === '0') {
      return;
    }
    try {
      if (sessionStorage.getItem('inkarr_signed_out') === '1') {
        sessionStorage.removeItem('inkarr_signed_out');
        return;
      }
    } catch {
      // Storage unavailable in private mode; skip auto-launch check.
    }
    window.location.assign('/api/auth/oidc/start');
  }, [sso?.autoLaunch, ssoError]);

  async function handleSubmit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError(null);
    setSubmitting(true);
    const result = await loginWithPassword({ username: username.trim(), password });
    setSubmitting(false);

    if (!result.ok) {
      setError(result.error.message);
      return;
    }

    onAuthenticated();
  }

  return (
    <div className="auth-layout">
      <div className="auth-card">
        <div className="auth-brand">
          <img src="/logo.svg" alt="" width={40} height={40} />
          <div>
            <h1>Sign in to Inkarr</h1>
            <p>Request eBooks for your household library.</p>
          </div>
        </div>

        {error && (
          <div className="alert-error" role="alert">
            {error}
          </div>
        )}

        {sso && (
          <a href="/api/auth/oidc/start" className="btn btn-primary btn-block">
            Sign in with {sso.buttonLabel}
          </a>
        )}

        {sso && !showPassword && (
          <button
            type="button"
            className="btn btn-ghost btn-block"
            onClick={() => setShowPassword(true)}
          >
            Sign in with password instead
          </button>
        )}

        {showPassword && (
          <form className="stack" onSubmit={(e) => void handleSubmit(e)}>
            <label className="field">
              <span>Username</span>
              <input
                type="text"
                required
                autoComplete="username"
                value={username}
                onChange={(e) => setUsername(e.target.value)}
              />
            </label>

            <label className="field">
              <span>Password</span>
              <input
                type="password"
                required
                autoComplete="current-password"
                value={password}
                onChange={(e) => setPassword(e.target.value)}
              />
            </label>

            <button type="submit" className="btn btn-primary" disabled={submitting}>
              {submitting ? 'Signing in…' : 'Sign in'}
            </button>
          </form>
        )}
      </div>
    </div>
  );
}
