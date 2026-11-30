import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  fetchSpokarrSettings,
  testSpokarrConnection,
  updateSpokarrSettings,
  type SpokarrSettings,
} from '../api/client.ts';

type SpokarrFormProps = {
  readonly initial: SpokarrSettings;
};

function SpokarrForm({ initial }: SpokarrFormProps) {
  const queryClient = useQueryClient();
  const [enabled, setEnabled] = useState(initial.enabled);
  const [serverAddress, setServerAddress] = useState(initial.serverAddress);
  const [publicAddress, setPublicAddress] = useState(initial.publicAddress);
  const [username, setUsername] = useState(initial.username);
  const [password, setPassword] = useState('');
  const [clearPassword, setClearPassword] = useState(false);
  const [allowMemberRequests, setAllowMemberRequests] = useState(initial.allowMemberRequests);
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'err'; text: string } | null>(null);

  const saveMutation = useMutation({
    mutationFn: () =>
      updateSpokarrSettings({
        enabled,
        serverAddress,
        publicAddress,
        username,
        password: password || null,
        clearPassword,
        allowMemberRequests,
      }),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setPassword('');
      setClearPassword(false);
      setFeedback({ kind: 'ok', text: 'Spokarr companion settings saved.' });
      void queryClient.invalidateQueries({ queryKey: ['settings', 'spokarr'] });
      void queryClient.invalidateQueries({ queryKey: ['catalog', 'audiobook'] });
    },
  });

  const testMutation = useMutation({
    mutationFn: () =>
      testSpokarrConnection({
        serverAddress,
        publicAddress,
        username,
        password: password || null,
      }),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      const { version, authenticatedUsername, role } = res.data.result;
      setFeedback({
        kind: 'ok',
        text: `Connected to Spokarr v${version} as ${authenticatedUsername} (${role}).`,
      });
    },
  });

  return (
    <form
      className="stack"
      onSubmit={(e) => {
        e.preventDefault();
        saveMutation.mutate();
      }}
    >
      {feedback && (
        <div className={feedback.kind === 'ok' ? 'alert-ok' : 'alert-error'} role="status">
          {feedback.text}
        </div>
      )}

      <label className="check">
        <input type="checkbox" checked={enabled} onChange={(e) => setEnabled(e.target.checked)} />
        Enable Spokarr audiobook companion
      </label>

      <div className="grid-2">
        <label className="field">
          <span>Server URL (internal)</span>
          <input
            type="url"
            placeholder="http://spokarr:5057"
            value={serverAddress}
            onChange={(e) => setServerAddress(e.target.value)}
          />
        </label>
        <label className="field">
          <span>Public URL (for browser links)</span>
          <input
            type="url"
            placeholder="https://spokarr.example.com"
            value={publicAddress}
            onChange={(e) => setPublicAddress(e.target.value)}
          />
        </label>
      </div>

      <div className="grid-2">
        <label className="field">
          <span>Companion username</span>
          <input
            type="text"
            placeholder="spokarr user"
            value={username}
            onChange={(e) => setUsername(e.target.value)}
          />
        </label>
        <label className="field">
          <span>
            Companion password{' '}
            {initial.hasPassword ? '(stored — leave blank to keep)' : '(required when enabled)'}
          </span>
          <input
            type="password"
            value={password}
            onChange={(e) => {
              setPassword(e.target.value);
              if (e.target.value) {
                setClearPassword(false);
              }
            }}
          />
        </label>
      </div>

      <div className="row-actions">
        <label className="check">
          <input
            type="checkbox"
            checked={allowMemberRequests}
            onChange={(e) => setAllowMemberRequests(e.target.checked)}
          />
          Allow signed-in members (with request permission) to request audiobooks
        </label>
        {initial.hasPassword && (
          <label className="check">
            <input
              type="checkbox"
              checked={clearPassword}
              onChange={(e) => setClearPassword(e.target.checked)}
            />
            Clear stored password
          </label>
        )}
      </div>

      <div className="row-actions">
        <button type="submit" className="btn btn-primary" disabled={saveMutation.isPending}>
          Save Spokarr settings
        </button>
        <button
          type="button"
          className="btn btn-ghost"
          disabled={!serverAddress || !username || testMutation.isPending}
          onClick={() => testMutation.mutate()}
        >
          Test connection
        </button>
      </div>
    </form>
  );
}

export function SpokarrSettingsPanel() {
  const query = useQuery({
    queryKey: ['settings', 'spokarr'],
    queryFn: ({ signal }) => fetchSpokarrSettings(signal),
  });

  return (
    <section className="card stack">
      <div>
        <h2>Audiobook Companion (Spokarr)</h2>
        <p className="muted">
          Show audiobook availability from Audiobookshelf/Spokarr on every book page and submit
          one-click audiobook requests through Spokarr.
        </p>
      </div>

      {query.isPending ? (
        <p className="muted">Loading settings…</p>
      ) : query.data?.ok ? (
        <SpokarrForm initial={query.data.data} />
      ) : (
        <div className="alert-error">Failed to load Spokarr settings.</div>
      )}
    </section>
  );
}
