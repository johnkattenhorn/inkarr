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

const REMOTE_PROVIDERS = new Set(['BookLore', 'Audiobookshelf', 'Kavita', 'Komga', 'CalibreWeb']);

function getServerPlaceholder(provider: string): string {
  switch (provider) {
    case 'BookLore':
      return 'http://booklore:6060';
    case 'Kavita':
      return 'http://kavita:5000';
    case 'Komga':
      return 'http://komga:25600';
    case 'CalibreWeb':
      return 'http://calibre-web-automated:8083';
    default:
      return 'http://audiobookshelf:13378';
  }
}

type RemoteFieldsProps = {
  readonly provider: string;
  readonly serverAddress: string;
  readonly publicAddress: string;
  readonly username: string;
  readonly apiKey: string;
  readonly hasApiKey: boolean;
  readonly libraryId: string;
  readonly onServerAddress: (value: string) => void;
  readonly onPublicAddress: (value: string) => void;
  readonly onUsername: (value: string) => void;
  readonly onApiKey: (value: string) => void;
  readonly onLibraryId: (value: string) => void;
};

function RemoteLibraryFields(props: RemoteFieldsProps) {
  const { provider } = props;
  const showsUsername = provider === 'CalibreWeb' || provider === 'Komga';
  const secretLabel =
    provider === 'CalibreWeb'
      ? 'Password'
      : provider === 'Komga'
        ? 'API key (or password if username set)'
        : 'API token';

  return (
    <>
      <div className="grid-2">
        <label className="field">
          <span>Internal server URL</span>
          <input
            type="url"
            placeholder={getServerPlaceholder(provider)}
            value={props.serverAddress}
            onChange={(e) => props.onServerAddress(e.target.value)}
          />
        </label>
        <label className="field">
          <span>Public reader URL (optional — used for &ldquo;Read&rdquo; links)</span>
          <input
            type="url"
            placeholder="https://books.example.com"
            value={props.publicAddress}
            onChange={(e) => props.onPublicAddress(e.target.value)}
          />
        </label>
      </div>

      {showsUsername && (
        <label className="field">
          <span>
            Username{' '}
            {provider === 'Komga' ? '(optional — leave blank to use X-API-Key)' : '(OPDS login)'}
          </span>
          <input
            type="text"
            placeholder={provider === 'CalibreWeb' ? 'admin' : ''}
            value={props.username}
            onChange={(e) => props.onUsername(e.target.value)}
          />
        </label>
      )}

      <div className="grid-2">
        <label className="field">
          <span>
            {secretLabel} {props.hasApiKey ? '(stored — leave blank to keep)' : ''}
          </span>
          <input
            type="password"
            value={props.apiKey}
            onChange={(e) => props.onApiKey(e.target.value)}
          />
        </label>
        {provider !== 'CalibreWeb' && (
          <label className="field">
            <span>Library ID {provider === 'Audiobookshelf' ? '(required)' : '(optional)'}</span>
            <input
              type="text"
              placeholder={provider === 'Audiobookshelf' ? 'lib_xxxxxxxx' : '1'}
              value={props.libraryId}
              onChange={(e) => props.onLibraryId(e.target.value)}
            />
          </label>
        )}
      </div>
    </>
  );
}

function LibraryForm({ initial }: LibraryFormProps) {
  const queryClient = useQueryClient();
  const [provider, setProvider] = useState(initial.provider);
  const [serverAddress, setServerAddress] = useState(initial.serverAddress);
  const [publicAddress, setPublicAddress] = useState(initial.publicAddress);
  const [username, setUsername] = useState(initial.username);
  const [apiKey, setApiKey] = useState('');
  const [libraryId, setLibraryId] = useState(initial.libraryId);
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'err'; text: string } | null>(null);

  const needsRemote = REMOTE_PROVIDERS.has(provider);
  const showsUsername = provider === 'CalibreWeb' || provider === 'Komga';

  const saveMutation = useMutation({
    mutationFn: () =>
      updateLibrarySettings({
        provider,
        serverAddress,
        publicAddress,
        username: showsUsername ? username : '',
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
        username: showsUsername ? username : '',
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
            <option value="Komga">Komga</option>
            <option value="CalibreWeb">Calibre-Web / CWA</option>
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
        <RemoteLibraryFields
          provider={provider}
          serverAddress={serverAddress}
          publicAddress={publicAddress}
          username={username}
          apiKey={apiKey}
          hasApiKey={initial.hasApiKey}
          libraryId={libraryId}
          onServerAddress={setServerAddress}
          onPublicAddress={setPublicAddress}
          onUsername={setUsername}
          onApiKey={setApiKey}
          onLibraryId={setLibraryId}
        />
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
          Connect BookLore, Audiobookshelf, Kavita, Komga, Calibre-Web / CWA, or a mounted local
          folder to detect owned books, trigger library scans, and link directly to your reader.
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
