import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  fetchCatalogSettings,
  testHardcoverConnection,
  updateCatalogSettings,
  type CatalogSettings,
} from '../api/client.ts';

function splitCsv(raw: string): string[] {
  return raw
    .split(/[,;]/)
    .map((x) => x.trim())
    .filter(Boolean);
}

function CatalogForm({ initial }: { readonly initial: CatalogSettings }) {
  const queryClient = useQueryClient();
  const [hardcoverToken, setHardcoverToken] = useState('');
  const [googleBooksKey, setGoogleBooksKey] = useState('');
  const [language, setLanguage] = useState(initial.contentLanguage);
  const [discoverGenres, setDiscoverGenres] = useState(initial.discoverGenres.join(', '));
  const [hiddenGenres, setHiddenGenres] = useState(initial.hiddenGenres.join(', '));
  const [rowItems, setRowItems] = useState(initial.rowItems);
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'err'; text: string } | null>(null);

  const saveMutation = useMutation({
    mutationFn: () =>
      updateCatalogSettings({
        hardcoverToken: hardcoverToken || null,
        clearHardcoverToken: false,
        googleBooksApiKey: googleBooksKey || null,
        clearGoogleBooksApiKey: false,
        contentLanguage: language,
        discoverGenres: splitCsv(discoverGenres),
        hiddenGenres: splitCsv(hiddenGenres),
        rowItems,
      }),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setHardcoverToken('');
      setGoogleBooksKey('');
      setFeedback({ kind: 'ok', text: 'Catalog settings saved.' });
      void queryClient.invalidateQueries({ queryKey: ['settings', 'catalog'] });
      void queryClient.invalidateQueries({ queryKey: ['catalog'] });
    },
  });

  const testMutation = useMutation({
    mutationFn: () => testHardcoverConnection(hardcoverToken || null),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFeedback({ kind: 'ok', text: `Connected to Hardcover as ${res.data.username}` });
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
          <span>
            Hardcover API token{' '}
            {initial.hasHardcoverToken ? '(stored — leave blank to keep)' : '(optional primary)'}
          </span>
          <input
            type="password"
            placeholder="Paste token from hardcover.app/account/api"
            value={hardcoverToken}
            onChange={(e) => setHardcoverToken(e.target.value)}
          />
        </label>

        <label className="field">
          <span>
            Google Books API key{' '}
            {initial.hasGoogleBooksApiKey
              ? '(stored — leave blank to keep)'
              : '(optional fallback)'}
          </span>
          <input
            type="password"
            placeholder="Optional Google Books key"
            value={googleBooksKey}
            onChange={(e) => setGoogleBooksKey(e.target.value)}
          />
        </label>
      </div>

      <div className="grid-2">
        <label className="field">
          <span>Content language</span>
          <input type="text" value={language} onChange={(e) => setLanguage(e.target.value)} />
        </label>
        <label className="field">
          <span>Items per Discover row (8–50)</span>
          <input
            type="number"
            min={8}
            max={50}
            value={rowItems}
            onChange={(e) => setRowItems(Number(e.target.value))}
          />
        </label>
      </div>

      <label className="field">
        <span>Discover genre rows (comma-separated)</span>
        <input
          type="text"
          value={discoverGenres}
          onChange={(e) => setDiscoverGenres(e.target.value)}
        />
      </label>

      <label className="field">
        <span>Hidden genres on Popular / New rows (comma-separated)</span>
        <input
          type="text"
          placeholder="e.g. Romance, Erotica"
          value={hiddenGenres}
          onChange={(e) => setHiddenGenres(e.target.value)}
        />
      </label>

      <div className="row-actions">
        <button type="submit" className="btn btn-primary" disabled={saveMutation.isPending}>
          Save catalog settings
        </button>
        <button
          type="button"
          className="btn btn-ghost"
          disabled={(!hardcoverToken && !initial.hasHardcoverToken) || testMutation.isPending}
          onClick={() => testMutation.mutate()}
        >
          Test Hardcover token
        </button>
      </div>
    </form>
  );
}

export function CatalogSettingsPanel() {
  const query = useQuery({
    queryKey: ['settings', 'catalog'],
    queryFn: ({ signal }) => fetchCatalogSettings(signal),
  });

  return (
    <section className="card stack">
      <div>
        <h2>Catalog &amp; Discovery</h2>
        <p className="muted">
          Hardcover powers rich series &amp; native Chaptarr IDs when configured; Open Library and
          Google Books work automatically as fallbacks with no API key required.
        </p>
      </div>

      {query.isPending ? (
        <p className="muted">Loading catalog settings…</p>
      ) : query.data?.ok ? (
        <CatalogForm initial={query.data.data} />
      ) : (
        <div className="alert-error">Failed to load catalog settings.</div>
      )}
    </section>
  );
}
