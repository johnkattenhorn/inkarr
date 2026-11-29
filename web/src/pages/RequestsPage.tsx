import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  approveBookRequest,
  declineBookRequest,
  deleteBookRequest,
  fetchRequests,
  type RequestDto,
  type UserSummary,
} from '../api/client.ts';
import { ManualRequestPanel } from './ManualRequestPanel.tsx';
import { ReleasePickerPanel } from './ReleasePickerPanel.tsx';

const STATUS_TABS = [
  { id: '', label: 'All' },
  { id: 'Pending', label: 'Pending' },
  { id: 'Downloading', label: 'Downloading' },
  { id: 'Available', label: 'Available' },
  { id: 'NotFound', label: 'Not Found' },
  { id: 'Failed', label: 'Failed' },
] as const;

function badgeClass(status: string): string {
  if (status === 'Available') {
    return 'badge badge-ok';
  }
  if (status === 'Declined' || status === 'Failed' || status === 'NotFound') {
    return 'badge badge-danger';
  }
  return 'badge';
}

type RequestCardProps = {
  readonly item: RequestDto;
  readonly user: UserSummary;
  readonly busy: boolean;
  readonly releasesOpen: boolean;
  readonly onToggleReleases: (id: string) => void;
  readonly onReleaseGrabbed: (message: string) => void;
  readonly onApprove: (id: string) => void;
  readonly onDecline: (id: string) => void;
  readonly onDelete: (id: string) => void;
};

function RequestCard({
  item,
  user,
  busy,
  releasesOpen,
  onToggleReleases,
  onReleaseGrabbed,
  onApprove,
  onDecline,
  onDelete,
}: RequestCardProps) {
  const id = item.id;
  const isActive = item.status === 'Searching' || item.status === 'Downloading';
  const canApprove =
    user.manageRequests &&
    (item.status === 'Pending' ||
      item.status === 'NotFound' ||
      item.status === 'Failed' ||
      item.status === 'Declined');
  const canDecline = user.manageRequests && item.status === 'Pending';
  const canDelete =
    user.manageRequests ||
    (item.requestedByUsername === user.username && item.status === 'Pending');

  return (
    <article className="request-card">
      <a href={`#/book/${encodeURIComponent(item.bookRef)}`} className="request-cover-link">
        <img
          src={item.coverImage ?? '/cover-placeholder.svg'}
          alt={item.title}
          className="request-cover"
          onError={(e) => {
            e.currentTarget.src = '/cover-placeholder.svg';
          }}
        />
      </a>
      <div className="request-body stack">
        <div className="row-actions">
          <a href={`#/book/${encodeURIComponent(item.bookRef)}`} className="request-title">
            {item.title}
          </a>
          <span className={badgeClass(item.status)}>{item.status}</span>
          <span className="badge">{item.preferredFormat}</span>
          {item.isStalled && <span className="badge badge-danger">Stalled</span>}
        </div>
        <div className="muted small">
          {item.primaryAuthor} · Requested by {item.requestedByUsername}
          {item.decidedByUsername ? ` · Decided by ${item.decidedByUsername}` : ''}
          {item.acquisitionClient ? ` · via ${item.acquisitionClient}` : ''}
        </div>

        {isActive && (
          <div className="progress-wrap">
            <div className="progress-track">
              <div
                className="progress-fill"
                style={{ width: `${Math.min(100, Math.max(4, Math.round(item.progress)))}%` }}
              />
            </div>
            <span className="muted small">
              {Math.round(item.progress)}%{item.eta ? ` · ETA ${item.eta}` : ''}
            </span>
          </div>
        )}

        {item.messageCode && (
          <div className="muted small">
            Status detail: <code>{item.messageCode}</code>
          </div>
        )}

        <div className="row-actions">
          {item.libraryLink && (
            <a href={item.libraryLink} target="_blank" rel="noreferrer" className="btn btn-primary">
              Read in Library
            </a>
          )}
          {item.canDownload && id && (
            <a href={`/api/requests/${encodeURIComponent(id)}/download`} className="btn btn-ghost">
              Download eBook
            </a>
          )}
          {canApprove && id && (
            <button
              type="button"
              className="btn btn-primary"
              disabled={busy}
              onClick={() => onApprove(id)}
            >
              {item.status === 'Pending' ? 'Approve' : 'Retry'}
            </button>
          )}
          {canDecline && id && (
            <button
              type="button"
              className="btn btn-ghost"
              disabled={busy}
              onClick={() => onDecline(id)}
            >
              Decline
            </button>
          )}
          {canDelete && id && (
            <button
              type="button"
              className="btn btn-ghost"
              disabled={busy}
              onClick={() => onDelete(id)}
            >
              Delete
            </button>
          )}
          {user.manageRequests && item.status !== 'Available' && id && (
            <button type="button" className="btn btn-ghost" onClick={() => onToggleReleases(id)}>
              {releasesOpen ? 'Hide releases' : 'View releases'}
            </button>
          )}
        </div>

        {releasesOpen && id && (
          <ReleasePickerPanel
            requestId={id}
            onGrabbed={onReleaseGrabbed}
            onClose={() => onToggleReleases(id)}
          />
        )}
      </div>
    </article>
  );
}

type RequestsPageProps = {
  readonly user: UserSummary;
};

export function RequestsPage({ user }: RequestsPageProps) {
  const queryClient = useQueryClient();
  const [statusFilter, setStatusFilter] = useState<string>('');
  const [showManual, setShowManual] = useState(false);
  const [openReleasesId, setOpenReleasesId] = useState<string | null>(null);
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'err'; text: string } | null>(null);

  const requestsQuery = useQuery({
    queryKey: ['requests', statusFilter],
    queryFn: ({ signal }) => fetchRequests(statusFilter || null, signal),
    refetchInterval: (query) => {
      const data = query.state.data;
      if (data?.ok) {
        const hasActive = data.data.requests.some(
          (r) => r.status === 'Searching' || r.status === 'Downloading',
        );
        return hasActive ? 5_000 : false;
      }
      return false;
    },
  });

  const refreshAll = () => {
    void queryClient.invalidateQueries({ queryKey: ['requests'] });
    void queryClient.invalidateQueries({ queryKey: ['catalog'] });
    void queryClient.invalidateQueries({ queryKey: ['system', 'status'] });
  };

  const approveMutation = useMutation({
    mutationFn: (id: string) => approveBookRequest(id),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFeedback({ kind: 'ok', text: `Approved "${res.data.request.title}".` });
      refreshAll();
    },
  });

  const declineMutation = useMutation({
    mutationFn: (id: string) => declineBookRequest(id),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFeedback({ kind: 'ok', text: `Declined "${res.data.request.title}".` });
      refreshAll();
    },
  });

  const deleteMutation = useMutation({
    mutationFn: (id: string) => deleteBookRequest(id),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFeedback({ kind: 'ok', text: 'Request removed.' });
      refreshAll();
    },
  });

  const busy = approveMutation.isPending || declineMutation.isPending || deleteMutation.isPending;

  return (
    <div className="stack-lg">
      <div className="discover-header">
        <div>
          <h1>{user.manageRequests ? 'All eBook Requests' : 'My eBook Requests'}</h1>
          <p className="muted">
            Track approvals, live downloads, scored releases, and ready-to-read titles.
          </p>
        </div>
        {user.canRequest && (
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => setShowManual((v) => !v)}
          >
            {showManual ? 'Close manual form' : '+ Manual Request'}
          </button>
        )}
      </div>

      {showManual && (
        <ManualRequestPanel
          defaultFormat={user.preferredFormat}
          onCreated={(text) => setFeedback({ kind: 'ok', text })}
          onClose={() => setShowManual(false)}
        />
      )}

      <div className="row-actions" role="tablist" aria-label="Filter requests by status">
        {STATUS_TABS.map((tab) => (
          <button
            key={tab.id || 'all'}
            type="button"
            role="tab"
            aria-selected={statusFilter === tab.id}
            className={statusFilter === tab.id ? 'btn btn-primary' : 'btn btn-ghost'}
            onClick={() => setStatusFilter(tab.id)}
          >
            {tab.label}
          </button>
        ))}
      </div>

      {feedback && (
        <div className={feedback.kind === 'ok' ? 'alert-ok' : 'alert-error'} role="status">
          {feedback.text}
        </div>
      )}

      {requestsQuery.isPending ? (
        <p className="muted">Loading requests…</p>
      ) : !requestsQuery.data?.ok ? (
        <div className="alert-error" role="alert">
          Could not load requests: {requestsQuery.data?.error.message ?? 'Unknown error'}
        </div>
      ) : requestsQuery.data.data.requests.length === 0 ? (
        <div className="card">
          <p className="muted">No requests match this filter yet.</p>
        </div>
      ) : (
        <div className="list">
          {requestsQuery.data.data.requests.map((item) => (
            <RequestCard
              key={item.id ?? item.bookRef}
              item={item}
              user={user}
              busy={busy}
              releasesOpen={item.id !== null && openReleasesId === item.id}
              onToggleReleases={(id) => setOpenReleasesId((cur) => (cur === id ? null : id))}
              onReleaseGrabbed={(text) => {
                setFeedback({ kind: 'ok', text });
                refreshAll();
              }}
              onApprove={(id) => approveMutation.mutate(id)}
              onDecline={(id) => declineMutation.mutate(id)}
              onDelete={(id) => deleteMutation.mutate(id)}
            />
          ))}
        </div>
      )}
    </div>
  );
}
