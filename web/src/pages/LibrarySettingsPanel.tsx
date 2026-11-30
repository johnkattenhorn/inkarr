import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  fetchLibrarySettings,
  testLibraryConnection,
  updateLibrarySettings,
  type LibrarySettings,
} from '../api/client.ts';

type LibraryFormProps = {
  readonly initial: LibrarySettings;
};

function LibraryForm({ initial }: LibraryFormProps) {
  const queryClient = useQueryClient();
  const [provider, setProvider] = useState(initial.provider);
  const [serverAddress, setServerAddress] = useState(initial.serverAddress);
  const [publicAddress, setPublicAddress] = useState(initial.publicAddress);
  const [apiKey, setApiKey] = useState('');
  const [libraryId, setLibraryId] = useState(initial.libraryId);
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'err'; text: string } | null>(null);

  const needsRemote =
    provider === 'BookLore' || provider === 'Audiobookshelf' || provider === 'Kavita';

  const saveMutation = useMutation({
    mutationFn: () =>
      updateLibrarySettings({
        provider,
        serverAddress,
        publicAddress,
        apiKey: apiKey || null,
        clearApiKey: false,
        libraryId,
      }),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setApiKey('');
      setFeedback({ kind: 'ok', text: 'Library adapter settings saved.' });
      void queryClient.invalidateQueries({ queryKey: ['settings', 'library'] });
      void queryClient.invalidateQueries({ queryKey: ['catalog'] });
    },
  });

  const testMutation = useMutation({
    mutationFn: () =>
      testLibraryConnection({
        provider,
        serverAddress,
        publicAddress,
        apiKey: apiKey || null,
        libraryId,
      }),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFeedback({ kind: 'ok', text: res.data.result.summary });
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

      <div className="grid-2">
        <label className="field">
          <span>Library provider</span>
          <select value={provider} onChange={(e) => setProvider(e.target.value)}>
            <option value="None">None</option>
            <option value="BookLore">BookLore (Recommended)</option>
            <option value="Audiobookshelf">Audiobookshelf (eBooks)</option>
            <option value="Kavita">Kavita (eBooks)</option>
            <option value="LocalFolder">Local eBook folder</option>
          </select>
        </label>
        <div className="field">
          <span>Mounted library directory (LIBRARY_DIR)</span>
          <div className="status-panel">
            <code>{initial.libraryDirectory}</code>
          </div>
        </div>
      </div>

      {needsRemote && (
        <>
          <div className="grid-2">
            <label className="field">
              <span>Internal server URL</span>
              <input
                type="url"
                placeholder={
                  provider === 'BookLore'
                    ? 'http://booklore:6060'
                    : provider === 'Kavita'
                      ? 'http://kavita:5000'
                      : 'http://audiobookshelf:13378'
                }
                value={serverAddress}
                onChange={(e) => setServerAddress(e.target.value)}
              />
            </label>
            <label className="field">
              <span>Public reader URL (optional — used for &ldquo;Read&rdquo; links)</span>
              <input
                type="url"
                placeholder="https://books.example.com"
                value={publicAddress}
                onChange={(e) => setPublicAddress(e.target.value)}
              />
            </label>
          </div>

          <div className="grid-2">
            <label className="field">
              <span>API token {initial.hasApiKey ? '(stored — leave blank to keep)' : ''}</span>
              <input type="password" value={apiKey} onChange={(e) => setApiKey(e.target.value)} />
            </label>
            <label className="field">
              <span>Library ID {provider === 'Audiobookshelf' ? '(required)' : '(optional)'}</span>
              <input
                type="text"
                placeholder={provider === 'Audiobookshelf' ? 'lib_xxxxxxxx' : '1'}
                value={libraryId}
                onChange={(e) => setLibraryId(e.target.value)}
              />
            </label>
          </div>
        </>
      )}

      <div className="row-actions">
        <button type="submit" className="btn btn-primary" disabled={saveMutation.isPending}>
          Save library settings
        </button>
        <button
          type="button"
          className="btn btn-ghost"
          disabled={testMutation.isPending}
          onClick={() => testMutation.mutate()}
        >
          Test library
        </button>
      </div>
    </form>
  );
}

export function LibrarySettingsPanel() {
  const query = useQuery({
    queryKey: ['settings', 'library'],
    queryFn: ({ signal }) => fetchLibrarySettings(signal),
  });

  return (
    <section className="card stack">
      <div>
        <h2>eBook Library &amp; Reader</h2>
        <p className="muted">
          Connect BookLore, Audiobookshelf, Kavita, or a mounted local folder to detect owned books,
          trigger library scans, and link directly to your reader.
        </p>
      </div>
      {query.isPending ? (
        <p className="muted">Loading library settings…</p>
      ) : query.data?.ok ? (
        <LibraryForm initial={query.data.data} />
      ) : (
        <div className="alert-error">Failed to load library settings.</div>
      )}
    </section>
  );
}
