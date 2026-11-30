import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  fetchBookAudiobookStatus,
  requestBookAudiobook,
  type AudiobookStatus,
} from '../api/client.ts';

function formatRuntime(minutes: number): string | null {
  if (minutes <= 0) {
    return null;
  }
  const hrs = Math.floor(minutes / 60);
  const mins = minutes % 60;
  return hrs > 0 ? `${hrs}h ${mins}m` : `${mins}m`;
}

function stateBadge(state: string): { label: string; className: string } {
  switch (state) {
    case 'available':
      return { label: 'Audiobook available', className: 'badge badge-ok' };
    case 'downloading':
      return { label: 'Audiobook downloading', className: 'badge' };
    case 'requested':
      return { label: 'Audiobook requested', className: 'badge' };
    case 'requestable':
      return { label: 'Audiobook on Audible', className: 'badge' };
    case 'not_found':
      return { label: 'No Audible match', className: 'badge' };
    default:
      return { label: 'Spokarr unreachable', className: 'badge' };
  }
}

type AudiobookCompanionBodyProps = {
  readonly bookRef: string;
  readonly data: AudiobookStatus;
};

function AudiobookCompanionBody({ bookRef, data }: AudiobookCompanionBodyProps) {
  const queryClient = useQueryClient();
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'err'; text: string } | null>(null);

  const requestMutation = useMutation({
    mutationFn: (asin: string) => requestBookAudiobook(bookRef, asin),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFeedback({
        kind: 'ok',
        text: `Audiobook requested in Spokarr (${res.data.status}).`,
      });
      void queryClient.invalidateQueries({ queryKey: ['catalog', 'audiobook', bookRef] });
    },
  });

  const badge = stateBadge(data.state);
  const match = data.match;
  const runtime = match ? formatRuntime(match.runtimeMinutes) : null;
  const narratorText =
    match && match.narrators.length > 0 ? `Narrated by ${match.narrators.join(', ')}` : null;

  return (
    <div className="audiobook-card stack">
      <div className="row-actions">
        <span className={badge.className}>{badge.label}</span>
        {runtime && <span className="muted small">{runtime}</span>}
        {match?.abridged && <span className="badge">Abridged</span>}
      </div>

      {narratorText && <div className="muted small">{narratorText}</div>}
      {data.state === 'unavailable' && data.errorMessage && (
        <div className="muted small">{data.errorMessage}</div>
      )}

      {feedback && (
        <div className={feedback.kind === 'ok' ? 'alert-ok' : 'alert-error'} role="status">
          {feedback.text}
        </div>
      )}

      <div className="row-actions">
        {data.state === 'available' && match?.listenLink && (
          <a href={match.listenLink} target="_blank" rel="noreferrer" className="btn btn-primary">
            Listen in Audiobookshelf
          </a>
        )}

        {data.state === 'requestable' && data.canRequest && match && (
          <button
            type="button"
            className="btn btn-primary"
            disabled={requestMutation.isPending}
            onClick={() => requestMutation.mutate(match.asin)}
          >
            {requestMutation.isPending ? 'Requesting…' : 'Request Audiobook'}
          </button>
        )}

        {match?.spokarrLink ? (
          <a href={match.spokarrLink} target="_blank" rel="noreferrer" className="btn btn-ghost">
            Open in Spokarr
          </a>
        ) : (
          data.searchLink && (
            <a href={data.searchLink} target="_blank" rel="noreferrer" className="btn btn-ghost">
              Search in Spokarr
            </a>
          )
        )}
      </div>
    </div>
  );
}

type AudiobookCompanionCardProps = {
  readonly bookRef: string;
};

export function AudiobookCompanionCard({ bookRef }: AudiobookCompanionCardProps) {
  const query = useQuery({
    queryKey: ['catalog', 'audiobook', bookRef],
    queryFn: ({ signal }) => fetchBookAudiobookStatus(bookRef, signal),
    staleTime: 60_000,
  });

  if (query.isPending) {
    return (
      <div className="audiobook-card">
        <span className="muted small">Checking audiobook availability…</span>
      </div>
    );
  }

  const res = query.data;
  if (!res?.ok || !res.data.enabled) {
    return null;
  }

  return <AudiobookCompanionBody key={bookRef} bookRef={bookRef} data={res.data} />;
}
