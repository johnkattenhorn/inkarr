import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  checkFollowsNow,
  createFollow,
  deleteFollow,
  fetchFollows,
  type FollowDto,
} from '../api/client.ts';

type FollowRowProps = {
  readonly item: FollowDto;
  readonly busy: boolean;
  readonly onUnfollow: (id: string) => void;
};

function FollowRow({ item, busy, onUnfollow }: FollowRowProps) {
  return (
    <div className="list-row">
      <div>
        <div className="row-actions">
          <strong>{item.targetName}</strong>
          <span className="badge">{item.kind}</span>
          {item.autoRequest && <span className="badge badge-ok">Auto-request</span>}
        </div>
        <div className="muted small">
          {String(item.seenCount)} known book(s) tracked
          {item.lastCheckedAt
            ? ` · Last checked ${new Date(item.lastCheckedAt).toLocaleString()}`
            : ''}
        </div>
      </div>
      <div className="row-actions">
        <a
          href={`#/list?kind=${encodeURIComponent(item.kind.toLowerCase())}&name=${encodeURIComponent(item.targetName)}`}
          className="btn btn-ghost"
        >
          Browse
        </a>
        <button
          type="button"
          className="btn btn-ghost"
          disabled={busy}
          onClick={() => onUnfollow(item.id)}
        >
          Unfollow
        </button>
      </div>
    </div>
  );
}

export function FollowsPage() {
  const queryClient = useQueryClient();
  const [kind, setKind] = useState<'Author' | 'Series'>('Author');
  const [targetName, setTargetName] = useState('');
  const [autoRequest, setAutoRequest] = useState(true);
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'err'; text: string } | null>(null);

  const followsQuery = useQuery({
    queryKey: ['follows'],
    queryFn: ({ signal }) => fetchFollows(signal),
  });

  const refresh = () => void queryClient.invalidateQueries({ queryKey: ['follows'] });

  const addMutation = useMutation({
    mutationFn: () => createFollow({ kind, targetName, autoRequest }),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setTargetName('');
      setFeedback({
        kind: 'ok',
        text: `Following ${res.data.follow.kind}: ${res.data.follow.targetName}.`,
      });
      refresh();
    },
  });

  const deleteMutation = useMutation({
    mutationFn: (id: string) => deleteFollow(id),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFeedback({ kind: 'ok', text: 'Follow removed.' });
      refresh();
    },
  });

  const checkMutation = useMutation({
    mutationFn: () => checkFollowsNow(),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFeedback({
        kind: 'ok',
        text: `Checked ${String(res.data.checkedFollows)} follow(s); auto-requested ${String(res.data.newBooksRequested)} new eBook(s).`,
      });
      refresh();
      void queryClient.invalidateQueries({ queryKey: ['requests'] });
    },
  });

  return (
    <div className="stack-lg">
      <div className="discover-header">
        <div>
          <h1>Followed Authors &amp; Series</h1>
          <p className="muted">
            Inkarr checks your followed authors and series hourly and automatically requests new
            releases.
          </p>
        </div>
        <button
          type="button"
          className="btn btn-ghost"
          disabled={checkMutation.isPending}
          onClick={() => checkMutation.mutate()}
        >
          Check for new books now
        </button>
      </div>

      {feedback && (
        <div className={feedback.kind === 'ok' ? 'alert-ok' : 'alert-error'} role="status">
          {feedback.text}
        </div>
      )}

      <section className="card stack">
        <h2>Add a Follow</h2>
        <form
          className="inline-form"
          onSubmit={(e) => {
            e.preventDefault();
            addMutation.mutate();
          }}
        >
          <select
            aria-label="Follow type"
            className="format-select"
            value={kind}
            onChange={(e) => setKind(e.target.value === 'Series' ? 'Series' : 'Author')}
          >
            <option value="Author">Author</option>
            <option value="Series">Series</option>
          </select>
          <input
            type="text"
            className="search-input"
            placeholder={kind === 'Author' ? 'e.g. Brandon Sanderson' : 'e.g. The Expanse'}
            aria-label="Author or series name"
            value={targetName}
            onChange={(e) => setTargetName(e.target.value)}
          />
          <label className="check">
            <input
              type="checkbox"
              checked={autoRequest}
              onChange={(e) => setAutoRequest(e.target.checked)}
            />
            Auto-request new books
          </label>
          <button
            type="submit"
            className="btn btn-primary"
            disabled={!targetName.trim() || addMutation.isPending}
          >
            Follow
          </button>
        </form>
      </section>

      {followsQuery.isPending ? (
        <p className="muted">Loading follows…</p>
      ) : !followsQuery.data?.ok ? (
        <div className="alert-error">Failed to load follows.</div>
      ) : followsQuery.data.data.follows.length === 0 ? (
        <div className="card">
          <p className="muted">You are not following any authors or series yet.</p>
        </div>
      ) : (
        <div className="list">
          {followsQuery.data.data.follows.map((item) => (
            <FollowRow
              key={item.id}
              item={item}
              busy={deleteMutation.isPending}
              onUnfollow={(id) => deleteMutation.mutate(id)}
            />
          ))}
        </div>
      )}
    </div>
  );
}
