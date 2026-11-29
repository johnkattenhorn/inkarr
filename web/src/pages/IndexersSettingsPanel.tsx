import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  fetchIndexerSettings,
  testIndexerConnection,
  updateIndexerSettings,
  type IndexerSettings,
} from '../api/client.ts';

type ProviderFieldsProps = {
  readonly label: string;
  readonly enabled: boolean;
  readonly address: string;
  readonly hasStoredKey: boolean;
  readonly apiKey: string;
  readonly categories: string;
  readonly placeholder: string;
  readonly testDisabled: boolean;
  readonly onEnabledChange: (v: boolean) => void;
  readonly onAddressChange: (v: string) => void;
  readonly onApiKeyChange: (v: string) => void;
  readonly onCategoriesChange: (v: string) => void;
  readonly onTest: () => void;
};

function ProviderFields({
  label,
  enabled,
  address,
  hasStoredKey,
  apiKey,
  categories,
  placeholder,
  testDisabled,
  onEnabledChange,
  onAddressChange,
  onApiKeyChange,
  onCategoriesChange,
  onTest,
}: ProviderFieldsProps) {
  return (
    <>
      <label className="check">
        <input
          type="checkbox"
          checked={enabled}
          onChange={(e) => onEnabledChange(e.target.checked)}
        />
        Enable {label}
      </label>
      <div className="grid-2">
        <label className="field">
          <span>{label} URL</span>
          <input
            type="url"
            placeholder={placeholder}
            value={address}
            onChange={(e) => onAddressChange(e.target.value)}
          />
        </label>
        <label className="field">
          <span>
            {label} API key {hasStoredKey ? '(stored)' : ''}
          </span>
          <input type="password" value={apiKey} onChange={(e) => onApiKeyChange(e.target.value)} />
        </label>
      </div>
      <div className="row-actions">
        <label className="field">
          <span>{label} categories</span>
          <input
            type="text"
            value={categories}
            onChange={(e) => onCategoriesChange(e.target.value)}
          />
        </label>
        <button type="button" className="btn btn-ghost" disabled={testDisabled} onClick={onTest}>
          Test {label}
        </button>
      </div>
    </>
  );
}

type IndexersFormProps = {
  readonly initial: IndexerSettings;
};

function IndexersForm({ initial }: IndexersFormProps) {
  const queryClient = useQueryClient();
  const [prowlarrEnabled, setProwlarrEnabled] = useState(initial.prowlarrEnabled);
  const [prowlarrAddress, setProwlarrAddress] = useState(initial.prowlarrAddress);
  const [prowlarrApiKey, setProwlarrApiKey] = useState('');
  const [prowlarrCategories, setProwlarrCategories] = useState(initial.prowlarrCategories);
  const [newznabEnabled, setNewznabEnabled] = useState(initial.newznabEnabled);
  const [newznabAddress, setNewznabAddress] = useState(initial.newznabAddress);
  const [newznabApiKey, setNewznabApiKey] = useState('');
  const [newznabCategories, setNewznabCategories] = useState(initial.newznabCategories);
  const [autoPickEnabled, setAutoPickEnabled] = useState(initial.autoPickEnabled);
  const [requireAuthor, setRequireAuthor] = useState(initial.requireAuthor);
  const [minAutoScore, setMinAutoScore] = useState(String(initial.minAutoScore));
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'err'; text: string } | null>(null);

  const saveMutation = useMutation({
    mutationFn: () =>
      updateIndexerSettings({
        prowlarrEnabled,
        prowlarrAddress,
        prowlarrApiKey: prowlarrApiKey || null,
        clearProwlarrApiKey: false,
        prowlarrCategories,
        newznabEnabled,
        newznabAddress,
        newznabApiKey: newznabApiKey || null,
        clearNewznabApiKey: false,
        newznabCategories,
        autoPickEnabled,
        requireAuthor,
        minAutoScore: Number.parseInt(minAutoScore, 10) || 50,
      }),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setProwlarrApiKey('');
      setNewznabApiKey('');
      setFeedback({ kind: 'ok', text: 'Indexer settings saved.' });
      void queryClient.invalidateQueries({ queryKey: ['settings', 'indexers'] });
    },
  });

  const testMutation = useMutation({
    mutationFn: (provider: 'Prowlarr' | 'Newznab') =>
      testIndexerConnection({
        provider,
        serverAddress: provider === 'Prowlarr' ? prowlarrAddress : newznabAddress,
        apiKey: (provider === 'Prowlarr' ? prowlarrApiKey : newznabApiKey) || null,
        categories: provider === 'Prowlarr' ? prowlarrCategories : newznabCategories,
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

      <ProviderFields
        label="Prowlarr"
        enabled={prowlarrEnabled}
        address={prowlarrAddress}
        hasStoredKey={initial.hasProwlarrApiKey}
        apiKey={prowlarrApiKey}
        categories={prowlarrCategories}
        placeholder="http://prowlarr:9696"
        testDisabled={!prowlarrAddress || testMutation.isPending}
        onEnabledChange={setProwlarrEnabled}
        onAddressChange={setProwlarrAddress}
        onApiKeyChange={setProwlarrApiKey}
        onCategoriesChange={setProwlarrCategories}
        onTest={() => testMutation.mutate('Prowlarr')}
      />

      <ProviderFields
        label="Newznab"
        enabled={newznabEnabled}
        address={newznabAddress}
        hasStoredKey={initial.hasNewznabApiKey}
        apiKey={newznabApiKey}
        categories={newznabCategories}
        placeholder="https://indexer.example.com"
        testDisabled={!newznabAddress || testMutation.isPending}
        onEnabledChange={setNewznabEnabled}
        onAddressChange={setNewznabAddress}
        onApiKeyChange={setNewznabApiKey}
        onCategoriesChange={setNewznabCategories}
        onTest={() => testMutation.mutate('Newznab')}
      />

      <div className="row-actions">
        <label className="check">
          <input
            type="checkbox"
            checked={autoPickEnabled}
            onChange={(e) => setAutoPickEnabled(e.target.checked)}
          />
          Auto-pick best scored eBook when Chaptarr is disabled
        </label>
        <label className="check">
          <input
            type="checkbox"
            checked={requireAuthor}
            onChange={(e) => setRequireAuthor(e.target.checked)}
          />
          Require author surname in release title
        </label>
        <label className="field">
          <span>Minimum auto-pick score</span>
          <input
            type="number"
            min={10}
            max={100}
            value={minAutoScore}
            onChange={(e) => setMinAutoScore(e.target.value)}
          />
        </label>
      </div>

      <div className="row-actions">
        <button type="submit" className="btn btn-primary" disabled={saveMutation.isPending}>
          Save indexer settings
        </button>
      </div>
    </form>
  );
}

export function IndexersSettingsPanel() {
  const query = useQuery({
    queryKey: ['settings', 'indexers'],
    queryFn: ({ signal }) => fetchIndexerSettings(signal),
  });

  return (
    <section className="card stack">
      <div>
        <h2>Direct Indexers (Prowlarr &amp; Newznab)</h2>
        <p className="muted">
          Powers manager &ldquo;View releases&rdquo; scoring and standalone auto-pick when Chaptarr
          is not enabled.
        </p>
      </div>
      {query.isPending ? (
        <p className="muted">Loading indexer settings…</p>
      ) : query.data?.ok ? (
        <IndexersForm initial={query.data.data} />
      ) : (
        <div className="alert-error">Failed to load indexer settings.</div>
      )}
    </section>
  );
}
