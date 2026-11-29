import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  deleteReadingListEntry,
  fetchReadingList,
  importGoodreadsCsv,
  requestReadingListEntry,
  syncHardcoverWantToRead,
  type ReadingListEntryDto,
  type UserSummary,
} from '../api/client.ts';

type ReadingListRowProps = {
  readonly entry: ReadingListEntryDto;
  readonly canRequest: boolean;
  readonly busy: boolean;
  readonly onRequest: (id: string) => void;
  readonly onRemove: (id: string) => void;
};

function ReadingListRow({ entry, canRequest, busy, onRequest, onRemove }: ReadingListRowProps) {
  return (
    <div className="list-row">
      <div>
        <div className="row-actions">
          <strong>{entry.title}</strong>
          <span className="badge">{entry.source}</span>
          {entry.requestId && <span className="badge badge-ok">Requested</span>}
        </div>
        <div className="muted small">
          {entry.primaryAuthor || 'Unknown author'}
          {entry.isbn13 ? ` · ISBN ${entry.isbn13}` : ''}
        </div>
      </div>
      <div className="row-actions">
        {!entry.requestId && canRequest && (
          <button
            type="button"
            className="btn btn-primary"
            disabled={busy}
            onClick={() => onRequest(entry.id)}
          >
            Request eBook
          </button>
        )}
        <button
          type="button"
          className="btn btn-ghost"
          disabled={busy}
          onClick={() => onRemove(entry.id)}
        >
          Remove
        </button>
      </div>
    </div>
  );
}

type ReadingListPageProps = {
  readonly user: UserSummary;
};

export function ReadingListPage({ user }: ReadingListPageProps) {
  const queryClient = useQueryClient();
  const [toReadOnly, setToReadOnly] = useState(true);
  const [hardcoverToken, setHardcoverToken] = useState('');
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'err'; text: string } | null>(null);

  const listQuery = useQuery({
    queryKey: ['reading-list'],
    queryFn: ({ signal }) => fetchReadingList(signal),
  });

  const refresh = () => void queryClient.invalidateQueries({ queryKey: ['reading-list'] });

  const syncHardcoverMutation = useMutation({
    mutationFn: () => syncHardcoverWantToRead(hardcoverToken.trim() || null),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setHardcoverToken('');
      setFeedback({
        kind: 'ok',
        text: `Synced Hardcover Want-to-Read: ${String(res.data.importedCount)} added, ${String(res.data.updatedCount)} updated.`,
      });
      refresh();
    },
  });

  const importCsvMutation = useMutation({
    mutationFn: (csvContent: string) => importGoodreadsCsv({ csvContent, toReadOnly }),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFeedback({
        kind: 'ok',
        text: `Imported Goodreads CSV: ${String(res.data.importedCount)} added, ${String(res.data.updatedCount)} updated.`,
      });
      refresh();
    },
  });

  const requestMutation = useMutation({
    mutationFn: (id: string) => requestReadingListEntry(id, user.preferredFormat),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFeedback({ kind: 'ok', text: `Requested "${res.data.request.title}".` });
      refresh();
      void queryClient.invalidateQueries({ queryKey: ['requests'] });
    },
  });

  const deleteMutation = useMutation({
    mutationFn: (id: string) => deleteReadingListEntry(id),
    onSuccess: () => refresh(),
  });

  async function handleFileChange(event: React.ChangeEvent<HTMLInputElement>) {
    const file = event.target.files?.[0];
    if (!file) {
      return;
    }
    const text = await file.text();
    importCsvMutation.mutate(text);
    event.target.value = '';
  }

  return (
    <div className="stack-lg">
      <div className="discover-header">
        <div>
          <h1>Reading List Sync</h1>
          <p className="muted">
            Import your Goodreads CSV export or sync your Hardcover Want-to-Read shelf, then request
            eBooks in one click.
          </p>
        </div>
      </div>

      {feedback && (
        <div className={feedback.kind === 'ok' ? 'alert-ok' : 'alert-error'} role="status">
          {feedback.text}
        </div>
      )}

      <div className="grid-2">
        <section className="card stack">
          <h2>Hardcover Want-to-Read</h2>
          <label className="field">
            <span>Personal token (optional — defaults to server Hardcover token)</span>
            <input
              type="password"
              placeholder="Leave blank to use server token"
              value={hardcoverToken}
              onChange={(e) => setHardcoverToken(e.target.value)}
            />
          </label>
          <button
            type="button"
            className="btn btn-primary"
            disabled={syncHardcoverMutation.isPending}
            onClick={() => syncHardcoverMutation.mutate()}
          >
            Sync Hardcover Want-to-Read
          </button>
        </section>

        <section className="card stack">
          <h2>Goodreads CSV Import</h2>
          <label className="check">
            <input
              type="checkbox"
              checked={toReadOnly}
              onChange={(e) => setToReadOnly(e.target.checked)}
            />
            Only import &ldquo;to-read&rdquo; shelf
          </label>
          <label className="field">
            <span>Select goodreads_library_export.csv (max 2 MB)</span>
            <input
              type="file"
              accept=".csv,text/csv"
              disabled={importCsvMutation.isPending}
              onChange={(e) => void handleFileChange(e)}
            />
          </label>
        </section>
      </div>

      {listQuery.isPending ? (
        <p className="muted">Loading reading list…</p>
      ) : !listQuery.data?.ok ? (
        <div className="alert-error">Could not load reading list.</div>
      ) : listQuery.data.data.entries.length === 0 ? (
        <div className="card">
          <p className="muted">No synced reading list books yet.</p>
        </div>
      ) : (
        <div className="list">
          {listQuery.data.data.entries.map((entry) => (
            <ReadingListRow
              key={entry.id}
              entry={entry}
              canRequest={user.canRequest}
              busy={requestMutation.isPending || deleteMutation.isPending}
              onRequest={(id) => requestMutation.mutate(id)}
              onRemove={(id) => deleteMutation.mutate(id)}
            />
          ))}
        </div>
      )}
    </div>
  );
}
