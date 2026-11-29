import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { grabRelease, searchRequestReleases, type ScoredRelease } from '../api/client.ts';

function formatBytes(bytes: number): string {
  if (bytes <= 0) {
    return '—';
  }
  if (bytes >= 1024 * 1024) {
    return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
  }
  return `${Math.round(bytes / 1024)} KB`;
}

type ReleasePickerPanelProps = {
  readonly requestId: string;
  readonly onGrabbed: (message: string) => void;
  readonly onClose: () => void;
};

export function ReleasePickerPanel({ requestId, onGrabbed, onClose }: ReleasePickerPanelProps) {
  const queryClient = useQueryClient();
  const [queryInput, setQueryInput] = useState('');
  const [activeQuery, setActiveQuery] = useState('');
  const [error, setError] = useState<string | null>(null);

  const releasesQuery = useQuery({
    queryKey: ['requests', requestId, 'releases', activeQuery],
    queryFn: ({ signal }) => searchRequestReleases(requestId, activeQuery || undefined, signal),
  });

  const grabMutation = useMutation({
    mutationFn: (release: ScoredRelease) =>
      grabRelease(requestId, {
        protocol: release.protocol,
        downloadAddress: release.downloadUri,
        releaseTitle: release.title,
      }),
    onSuccess: (res) => {
      if (!res.ok) {
        setError(res.error.message);
        return;
      }
      void queryClient.invalidateQueries({ queryKey: ['requests'] });
      onGrabbed(
        `Sent to ${res.data.request.acquisitionClient ?? 'download client'} (${res.data.request.status}).`,
      );
      onClose();
    },
  });

  const data = releasesQuery.data?.ok ? releasesQuery.data.data : null;

  return (
    <div className="release-drawer stack">
      <div className="row-head">
        <strong>Scored Releases</strong>
        <button type="button" className="btn btn-ghost" onClick={onClose}>
          Close
        </button>
      </div>

      <form
        className="inline-form"
        onSubmit={(e) => {
          e.preventDefault();
          setActiveQuery(queryInput.trim());
        }}
      >
        <input
          type="text"
          className="search-input"
          placeholder={data ? `Query: ${data.query}` : 'Custom indexer query…'}
          aria-label="Custom indexer query"
          value={queryInput}
          onChange={(e) => setQueryInput(e.target.value)}
        />
        <button type="submit" className="btn btn-ghost">
          Search
        </button>
      </form>

      {error && (
        <div className="alert-error" role="alert">
          {error}
        </div>
      )}

      {releasesQuery.isPending ? (
        <div className="loading-banner" role="status">
          <span className="spinner" aria-hidden="true" />
          Searching configured indexers…
        </div>
      ) : !releasesQuery.data?.ok ? (
        <div className="alert-error" role="alert">
          {releasesQuery.data?.error.message ?? 'Indexer search failed.'}
        </div>
      ) : data && data.releases.length === 0 ? (
        <p className="muted small">No releases returned for &ldquo;{data.query}&rdquo;.</p>
      ) : (
        <div className="list">
          {data?.releases.map((rel) => {
            const clientReady =
              rel.protocol === 'usenet' ? data.hasUsenetClient : data.hasTorrentClient;
            return (
              <div key={rel.releaseKey} className="release-row">
                <div className="stack">
                  <div className="row-actions">
                    <span className={rel.autoPickAllowed ? 'badge badge-ok' : 'badge'}>
                      Score {String(rel.score)}
                    </span>
                    <span className="badge">{rel.protocol}</span>
                    <span className="badge">{rel.indexer}</span>
                    <span className="muted small">{formatBytes(rel.sizeBytes)}</span>
                    {rel.seeders !== null && (
                      <span className="muted small">{String(rel.seeders)} seeders</span>
                    )}
                  </div>
                  <div className="small">{rel.title}</div>
                  <div className="row-actions">
                    {rel.positiveSignals.map((sig) => (
                      <span key={`+${sig}`} className="badge badge-ok">
                        +{sig}
                      </span>
                    ))}
                    {rel.negativeSignals.map((sig) => (
                      <span key={`-${sig}`} className="badge badge-danger">
                        -{sig}
                      </span>
                    ))}
                  </div>
                </div>
                <button
                  type="button"
                  className="btn btn-primary"
                  disabled={!clientReady || grabMutation.isPending}
                  title={clientReady ? undefined : `Enable a ${rel.protocol} client in Settings`}
                  onClick={() => {
                    setError(null);
                    grabMutation.mutate(rel);
                  }}
                >
                  Grab
                </button>
              </div>
            );
          })}
        </div>
      )}
    </div>
  );
}
