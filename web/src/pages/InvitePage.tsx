import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { fetchInviteInfo, redeemInvite } from '../api/client.ts';

type InvitePageProps = {
  readonly token: string;
  readonly onAuthenticated: () => void;
};

export function InvitePage({ token, onAuthenticated }: InvitePageProps) {
  const [username, setUsername] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const infoQuery = useQuery({
    queryKey: ['invite', token],
    queryFn: ({ signal }) => fetchInviteInfo(token, signal),
  });

  async function handleSubmit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError(null);
    setSubmitting(true);
    const result = await redeemInvite(token, {
      username: username.trim(),
      email: email.trim() || null,
      password,
    });
    setSubmitting(false);

    if (!result.ok) {
      setError(result.error.message);
      return;
    }

    window.location.hash = '#/';
    onAuthenticated();
  }

  const info = infoQuery.data;

  return (
    <div className="auth-layout">
      <div className="auth-card">
        <div className="auth-brand">
          <img src="/logo.svg" alt="" width={40} height={40} />
          <div>
            <h1>Join Inkarr</h1>
            <p>Create your account from an invite link.</p>
          </div>
        </div>

        {infoQuery.isPending ? (
          <p className="muted">Validating invite link…</p>
        ) : !info?.ok || !info.data.valid ? (
          <div className="alert-error" role="alert">
            This invite link is invalid, expired, or has already been used.
          </div>
        ) : (
          <form className="stack" onSubmit={(e) => void handleSubmit(e)}>
            {info.data.label && <div className="pill">{info.data.label}</div>}
            {error && (
              <div className="alert-error" role="alert">
                {error}
              </div>
            )}

            <label className="field">
              <span>Username</span>
              <input
                type="text"
                required
                minLength={2}
                maxLength={64}
                value={username}
                onChange={(e) => setUsername(e.target.value)}
              />
            </label>

            <label className="field">
              <span>Email (optional)</span>
              <input type="email" value={email} onChange={(e) => setEmail(e.target.value)} />
            </label>

            <label className="field">
              <span>Password (min. 8 characters)</span>
              <input
                type="password"
                required
                minLength={8}
                value={password}
                onChange={(e) => setPassword(e.target.value)}
              />
            </label>

            <button type="submit" className="btn btn-primary" disabled={submitting}>
              {submitting ? 'Creating account…' : 'Create account'}
            </button>
          </form>
        )}
      </div>
    </div>
  );
}
