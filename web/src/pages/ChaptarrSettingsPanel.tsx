import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  fetchChaptarrSettings,
  testChaptarrConnection,
  updateChaptarrSettings,
  type ChaptarrSettings,
  type ChaptarrTestResult,
} from '../api/client.ts';

function parseOptionalInt(value: string): number | null {
  const trimmed = value.trim();
  if (!trimmed) {
    return null;
  }
  const parsed = Number.parseInt(trimmed, 10);
  return Number.isNaN(parsed) ? null : parsed;
}

type ChaptarrProfileFieldsProps = {
  readonly discovered: ChaptarrTestResult | null;
  readonly rootFolderPath: string;
  readonly qualityProfileId: string;
  readonly metadataProfileId: string;
  readonly pathFrom: string;
  readonly pathTo: string;
  readonly onRootFolderChange: (value: string) => void;
  readonly onQualityChange: (value: string) => void;
  readonly onMetadataChange: (value: string) => void;
  readonly onPathFromChange: (value: string) => void;
  readonly onPathToChange: (value: string) => void;
};

function ChaptarrProfileFields({
  discovered,
  rootFolderPath,
  qualityProfileId,
  metadataProfileId,
  pathFrom,
  pathTo,
  onRootFolderChange,
  onQualityChange,
  onMetadataChange,
  onPathFromChange,
  onPathToChange,
}: ChaptarrProfileFieldsProps) {
  return (
    <>
      <div className="grid-2">
        <label className="field">
          <span>eBook root folder</span>
          {discovered && discovered.rootFolders.length > 0 ? (
            <select value={rootFolderPath} onChange={(e) => onRootFolderChange(e.target.value)}>
              <option value="">Select root folder…</option>
              {discovered.rootFolders.map((rf) => (
                <option key={rf.path} value={rf.path}>
                  {rf.name ? `${rf.name} (${rf.path})` : rf.path}
                </option>
              ))}
            </select>
          ) : (
            <input
              type="text"
              placeholder="/books/ebooks"
              value={rootFolderPath}
              onChange={(e) => onRootFolderChange(e.target.value)}
            />
          )}
        </label>

        <label className="field">
          <span>Quality profile</span>
          {discovered && discovered.qualityProfiles.length > 0 ? (
            <select value={qualityProfileId} onChange={(e) => onQualityChange(e.target.value)}>
              <option value="">Select quality profile…</option>
              {discovered.qualityProfiles.map((p) => (
                <option key={p.id} value={String(p.id)}>
                  {p.name}
                </option>
              ))}
            </select>
          ) : (
            <input
              type="number"
              min={1}
              placeholder="1"
              value={qualityProfileId}
              onChange={(e) => onQualityChange(e.target.value)}
            />
          )}
        </label>
      </div>

      <div className="grid-2">
        <label className="field">
          <span>Metadata profile</span>
          {discovered && discovered.metadataProfiles.length > 0 ? (
            <select value={metadataProfileId} onChange={(e) => onMetadataChange(e.target.value)}>
              <option value="">Select metadata profile…</option>
              {discovered.metadataProfiles.map((p) => (
                <option key={p.id} value={String(p.id)}>
                  {p.name}
                </option>
              ))}
            </select>
          ) : (
            <input
              type="number"
              min={1}
              placeholder="1"
              value={metadataProfileId}
              onChange={(e) => onMetadataChange(e.target.value)}
            />
          )}
        </label>
        <div className="grid-2">
          <label className="field">
            <span>Remote path prefix (Chaptarr)</span>
            <input
              type="text"
              placeholder="/books"
              value={pathFrom}
              onChange={(e) => onPathFromChange(e.target.value)}
            />
          </label>
          <label className="field">
            <span>Local path prefix (Inkarr)</span>
            <input
              type="text"
              placeholder="/library"
              value={pathTo}
              onChange={(e) => onPathToChange(e.target.value)}
            />
          </label>
        </div>
      </div>
    </>
  );
}

type ChaptarrFormProps = {
  readonly initial: ChaptarrSettings;
};

function ChaptarrForm({ initial }: ChaptarrFormProps) {
  const queryClient = useQueryClient();
  const [enabled, setEnabled] = useState(initial.enabled);
  const [serverAddress, setServerAddress] = useState(initial.serverAddress);
  const [apiKey, setApiKey] = useState('');
  const [rootFolderPath, setRootFolderPath] = useState(initial.rootFolderPath);
  const [qualityProfileId, setQualityProfileId] = useState(
    initial.qualityProfileId === null ? '' : String(initial.qualityProfileId),
  );
  const [metadataProfileId, setMetadataProfileId] = useState(
    initial.metadataProfileId === null ? '' : String(initial.metadataProfileId),
  );
  const [pathFrom, setPathFrom] = useState(initial.pathFrom);
  const [pathTo, setPathTo] = useState(initial.pathTo);
  const [discovered, setDiscovered] = useState<ChaptarrTestResult | null>(null);
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'err'; text: string } | null>(null);

  const saveMutation = useMutation({
    mutationFn: () =>
      updateChaptarrSettings({
        enabled,
        serverAddress,
        apiKey: apiKey || null,
        clearApiKey: false,
        rootFolderPath,
        qualityProfileId: parseOptionalInt(qualityProfileId),
        metadataProfileId: parseOptionalInt(metadataProfileId),
        pathFrom,
        pathTo,
      }),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setApiKey('');
      setFeedback({ kind: 'ok', text: 'Chaptarr settings saved.' });
      void queryClient.invalidateQueries({ queryKey: ['settings', 'chaptarr'] });
    },
  });

  const testMutation = useMutation({
    mutationFn: () =>
      testChaptarrConnection({
        serverAddress,
        apiKey: apiKey || null,
      }),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      const info = res.data.result;
      setDiscovered(info);
      if (!rootFolderPath && info.rootFolders[0]) {
        setRootFolderPath(info.rootFolders[0].path);
      }
      if (!qualityProfileId && info.qualityProfiles[0]) {
        setQualityProfileId(String(info.qualityProfiles[0].id));
      }
      if (!metadataProfileId && info.metadataProfiles[0]) {
        setMetadataProfileId(String(info.metadataProfiles[0].id));
      }
      setFeedback({
        kind: 'ok',
        text: `Connected to Chaptarr v${info.version} (${String(info.rootFolders.length)} eBook root folders).`,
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
        Enable Chaptarr eBook dispatch
      </label>

      <div className="grid-2">
        <label className="field">
          <span>Chaptarr URL</span>
          <input
            type="url"
            placeholder="http://chaptarr:8787"
            value={serverAddress}
            onChange={(e) => setServerAddress(e.target.value)}
          />
        </label>
        <label className="field">
          <span>API key {initial.hasApiKey ? '(stored — leave blank to keep)' : ''}</span>
          <input type="password" value={apiKey} onChange={(e) => setApiKey(e.target.value)} />
        </label>
      </div>

      <ChaptarrProfileFields
        discovered={discovered}
        rootFolderPath={rootFolderPath}
        qualityProfileId={qualityProfileId}
        metadataProfileId={metadataProfileId}
        pathFrom={pathFrom}
        pathTo={pathTo}
        onRootFolderChange={setRootFolderPath}
        onQualityChange={setQualityProfileId}
        onMetadataChange={setMetadataProfileId}
        onPathFromChange={setPathFrom}
        onPathToChange={setPathTo}
      />

      <div className="row-actions">
        <button type="submit" className="btn btn-primary" disabled={saveMutation.isPending}>
          Save Chaptarr settings
        </button>
        <button
          type="button"
          className="btn btn-ghost"
          disabled={!serverAddress || testMutation.isPending}
          onClick={() => testMutation.mutate()}
        >
          Test &amp; load profiles
        </button>
      </div>
    </form>
  );
}

export function ChaptarrSettingsPanel() {
  const query = useQuery({
    queryKey: ['settings', 'chaptarr'],
    queryFn: ({ signal }) => fetchChaptarrSettings(signal),
  });

  return (
    <section className="card stack">
      <div>
        <h2>Acquisition Backend (Chaptarr eBooks)</h2>
        <p className="muted">
          Dispatches approved requests to Chaptarr with eBooks monitored and audiobooks disabled.
        </p>
      </div>
      {query.isPending ? (
        <p className="muted">Loading Chaptarr settings…</p>
      ) : query.data?.ok ? (
        <ChaptarrForm initial={query.data.data} />
      ) : (
        <div className="alert-error">Failed to load Chaptarr settings.</div>
      )}
    </section>
  );
}
