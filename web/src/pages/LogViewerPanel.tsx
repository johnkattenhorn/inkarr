import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { fetchRecentLogs } from '../api/client.ts';

export function LogViewerPanel() {
  const [level, setLevel] = useState('');
  const logsQuery = useQuery({
    queryKey: ['settings', 'logs', level],
    queryFn: ({ signal }) => fetchRecentLogs(level || null, signal),
  });

  return (
    <section className="card stack">
      <div className="row-head">
        <div>
          <h2>Application Logs</h2>
          <p className="muted small">
            Recent server events (API keys, Bearer tokens, and webhook secrets are automatically
            redacted).
          </p>
        </div>
        <div className="row-actions">
          <select
            aria-label="Filter log level"
            className="format-select"
            value={level}
            onChange={(e) => setLevel(e.target.value)}
          >
            <option value="">All levels</option>
            <option value="Information">Information</option>
            <option value="Warning">Warning</option>
            <option value="Error">Error</option>
          </select>
          <button type="button" className="btn btn-ghost" onClick={() => void logsQuery.refetch()}>
            Refresh
          </button>
        </div>
      </div>

      {logsQuery.isPending ? (
        <p className="muted">Loading logs…</p>
      ) : !logsQuery.data?.ok ? (
        <div className="alert-error">Failed to load logs.</div>
      ) : logsQuery.data.data.entries.length === 0 ? (
        <p className="muted small">No log entries match this filter.</p>
      ) : (
        <div className="log-box" role="log">
          {logsQuery.data.data.entries.map((entry, idx) => (
            <div key={`${entry.timestamp}-${String(idx)}`} className="log-line">
              <span className="muted">{entry.timestamp.slice(11, 19)}</span>{' '}
              <span className={entry.level === 'Error' ? 'status-error' : 'badge'}>
                {entry.level}
              </span>{' '}
              <span>{entry.message}</span>
            </div>
          ))}
        </div>
      )}
    </section>
  );
}
