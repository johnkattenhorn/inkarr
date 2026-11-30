import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  approveBookRequest,
  createBookRequest,
  declineBookRequest,
  fetchBookDetail,
  fetchMyReaderProfile,
  sendBookToKindle,
  type CatalogBook,
  type EbookFormat,
  type UserSummary,
} from '../api/client.ts';
import { AudiobookCompanionCard } from '../components/AudiobookCompanionCard.tsx';
import { shareOrDownloadEbook, supportsFileShare } from '../reader/shareBook.ts';

const EBOOK_FORMATS: readonly EbookFormat[] = ['Epub', 'Kepub', 'Azw3', 'Mobi', 'Pdf', 'Any'];

function parseFormat(value: string): EbookFormat {
  for (const fmt of EBOOK_FORMATS) {
    if (fmt === value) {
      return fmt;
    }
  }
  return 'Epub';
}

type AvailableBookActionsProps = {
  readonly book: CatalogBook;
  readonly busy: boolean;
  readonly onFeedback: (feedback: { kind: 'ok' | 'err'; text: string } | null) => void;
};

function AvailableBookActions({ book, busy, onFeedback }: AvailableBookActionsProps) {
  const [sharing, setSharing] = useState(false);
  const status = book.status;
  const isAvailable = status?.state === 'Available';
  const profileQuery = useQuery({
    queryKey: ['profile'],
    queryFn: ({ signal }) => fetchMyReaderProfile(signal),
    enabled: Boolean(isAvailable && status?.canDownload),
    staleTime: 60_000,
  });

  const kindleMutation = useMutation({
    mutationFn: () => sendBookToKindle(book.ref),
    onSuccess: (res) => {
      if (!res.ok) {
        onFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      onFeedback({ kind: 'ok', text: `Sent to ${res.data.recipientAddress}.` });
    },
  });

  if (!isAvailable || !status) {
    return null;
  }

  const downloadUrl = `/api/catalog/books/${encodeURIComponent(book.ref)}/download`;
  const downloadLabel = status.downloadFormat
    ? `Download ${status.downloadFormat}`
    : 'Download eBook';
  const showShareButton = supportsFileShare();
  const profile = profileQuery.data?.ok ? profileQuery.data.data : null;
  const isKindleFormat =
    !status.downloadFormat || status.downloadFormat === 'EPUB' || status.downloadFormat === 'PDF';
  const isEmbeddedReaderFormat =
    !status.downloadFormat || status.downloadFormat === 'EPUB' || status.downloadFormat === 'KEPUB';
  const showReadInInkarr = Boolean(status.canDownload && isEmbeddedReaderFormat);
  const showKindleButton = Boolean(
    status.canDownload && isKindleFormat && profile?.smtpEnabled && profile.kindleEmail,
  );
  const readerHref = `#/read/${encodeURIComponent(book.ref)}`;

  async function handleShareToReader() {
    setSharing(true);
    onFeedback(null);
    try {
      const outcome = await shareOrDownloadEbook(downloadUrl, book.title, status?.downloadFormat);
      if (outcome === 'downloaded') {
        onFeedback({ kind: 'ok', text: 'Downloaded eBook file.' });
      }
    } catch (err) {
      onFeedback({
        kind: 'err',
        text: err instanceof Error ? err.message : 'Could not open eBook in reader app.',
      });
    } finally {
      setSharing(false);
    }
  }

  return (
    <>
      {status.readLink && (
        <a href={status.readLink} target="_blank" rel="noreferrer" className="btn btn-primary">
          Read in {status.libraryProvider ?? 'Library'}
        </a>
      )}
      {status.canDownload && (
        <>
          {showReadInInkarr && (
            <a href={readerHref} className={status.readLink ? 'btn btn-ghost' : 'btn btn-primary'}>
              Read in Inkarr
            </a>
          )}
          {showShareButton && (
            <button
              type="button"
              className={status.readLink || showReadInInkarr ? 'btn btn-ghost' : 'btn btn-primary'}
              disabled={busy || sharing || kindleMutation.isPending}
              onClick={() => void handleShareToReader()}
            >
              {sharing ? 'Preparing eBook…' : 'Open in Reader App'}
            </button>
          )}
          {showKindleButton && (
            <button
              type="button"
              className="btn btn-ghost"
              disabled={busy || sharing || kindleMutation.isPending}
              onClick={() => kindleMutation.mutate()}
            >
              {kindleMutation.isPending ? 'Sending to Kindle…' : 'Send to Kindle'}
            </button>
          )}
          <a
            href={downloadUrl}
            className={
              status.readLink || showReadInInkarr || showShareButton
                ? 'btn btn-ghost'
                : 'btn btn-primary'
            }
          >
            {downloadLabel}
          </a>
        </>
      )}
    </>
  );
}

type BookActionBarProps = {
  readonly book: CatalogBook;
  readonly user: UserSummary;
};

function BookActionBar({ book, user }: BookActionBarProps) {
  const queryClient = useQueryClient();
  const [format, setFormat] = useState<EbookFormat>(user.preferredFormat);
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'err'; text: string } | null>(null);

  const invalidate = () => {
    void queryClient.invalidateQueries({ queryKey: ['catalog', 'book', book.ref] });
    void queryClient.invalidateQueries({ queryKey: ['requests'] });
    void queryClient.invalidateQueries({ queryKey: ['system', 'status'] });
  };

  const requestMutation = useMutation({
    mutationFn: () => createBookRequest({ bookRef: book.ref, preferredFormat: format }),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFeedback({
        kind: 'ok',
        text: `Request created (${res.data.request.status}).`,
      });
      invalidate();
    },
  });

  const approveMutation = useMutation({
    mutationFn: (id: string) => approveBookRequest(id),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFeedback({ kind: 'ok', text: `Request approved (${res.data.request.status}).` });
      invalidate();
    },
  });

  const declineMutation = useMutation({
    mutationFn: (id: string) => declineBookRequest(id),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFeedback({ kind: 'ok', text: 'Request declined.' });
      invalidate();
    },
  });

  const status = book.status;
  const reqId = status?.requestId ?? null;
  const busy = requestMutation.isPending || approveMutation.isPending || declineMutation.isPending;
  const canRequestAgain =
    !status ||
    status.state === 'Declined' ||
    status.state === 'NotFound' ||
    status.state === 'Failed';

  return (
    <div className="stack">
      {feedback && (
        <div className={feedback.kind === 'ok' ? 'alert-ok' : 'alert-error'} role="status">
          {feedback.text}
        </div>
      )}

      {status && (status.state === 'Searching' || status.state === 'Downloading') && (
        <div className="progress-wrap">
          <div className="progress-track">
            <div
              className="progress-fill"
              style={{ width: `${Math.min(100, Math.max(6, Math.round(status.progress)))}%` }}
            />
          </div>
          <span className="muted small">
            {status.state} · {Math.round(status.progress)}%
          </span>
        </div>
      )}

      <div className="row-actions">
        <AvailableBookActions book={book} busy={busy} onFeedback={setFeedback} />

        {status?.state === 'Pending' && (
          <>
            <span className="badge">Pending approval</span>
            {user.manageRequests && reqId && (
              <>
                <button
                  type="button"
                  className="btn btn-primary"
                  disabled={busy}
                  onClick={() => approveMutation.mutate(reqId)}
                >
                  Approve
                </button>
                <button
                  type="button"
                  className="btn btn-ghost"
                  disabled={busy}
                  onClick={() => declineMutation.mutate(reqId)}
                >
                  Decline
                </button>
              </>
            )}
          </>
        )}

        {canRequestAgain && user.canRequest && (
          <>
            <select
              aria-label="Preferred eBook format"
              className="format-select"
              value={format}
              onChange={(e) => setFormat(parseFormat(e.target.value))}
            >
              {EBOOK_FORMATS.map((fmt) => (
                <option key={fmt} value={fmt}>
                  {fmt}
                </option>
              ))}
            </select>
            <button
              type="button"
              className="btn btn-primary"
              disabled={busy}
              onClick={() => requestMutation.mutate()}
            >
              {status ? 'Request Again' : 'Request eBook'}
            </button>
          </>
        )}

        {book.sourceUrl && (
          <a href={book.sourceUrl} target="_blank" rel="noreferrer" className="btn btn-ghost">
            View on {book.provider}
          </a>
        )}
      </div>
    </div>
  );
}

type BookDetailPageProps = {
  readonly bookRef: string;
  readonly user: UserSummary;
};

export function BookDetailPage({ bookRef, user }: BookDetailPageProps) {
  const detailQuery = useQuery({
    queryKey: ['catalog', 'book', bookRef],
    queryFn: ({ signal }) => fetchBookDetail(bookRef, signal),
    staleTime: 30_000,
    refetchInterval: (query) => {
      const data = query.state.data;
      if (data?.ok) {
        const state = data.data.book.status?.state;
        if (state === 'Searching' || state === 'Downloading') {
          return 5_000;
        }
      }
      return false;
    },
  });

  if (detailQuery.isPending) {
    return (
      <div className="detail-hero">
        <div className="detail-inner">
          <div className="skel detail-cover-skel" />
          <div className="stack">
            <div className="skel skel-heading" />
            <div className="skel skel-line" />
          </div>
        </div>
      </div>
    );
  }

  const res = detailQuery.data;
  if (!res?.ok) {
    return (
      <div className="alert-error" role="alert">
        Could not load book details: {res?.error.message ?? 'Book not found'}
      </div>
    );
  }

  const book = res.data.book;
  const cover = book.coverUrl ?? book.coverSmallUrl ?? '/cover-placeholder.svg';

  return (
    <div className="stack-lg">
      <section className="detail-hero">
        {book.coverUrl && (
          <div className="detail-bg" style={{ backgroundImage: `url("${book.coverUrl}")` }} />
        )}
        <div className="detail-inner">
          <img
            src={cover}
            alt={book.title}
            className="detail-cover"
            onError={(e) => {
              e.currentTarget.src = '/cover-placeholder.svg';
            }}
          />
          <div className="detail-info stack">
            <div className="row-actions">
              <span className="badge">{book.provider}</span>
              {book.language && <span className="badge">{book.language.toUpperCase()}</span>}
              {book.status && <span className="badge badge-ok">{book.status.state}</span>}
            </div>

            <h1>{book.title}</h1>
            {book.subtitle && <div className="detail-subtitle">{book.subtitle}</div>}

            <div className="detail-facts">
              {book.authors.length > 0 && (
                <span>
                  <strong>By </strong>
                  {book.authors.map((author, idx) => (
                    <span key={author}>
                      {idx > 0 ? ', ' : ''}
                      <a href={`#/list?kind=author&name=${encodeURIComponent(author)}`}>{author}</a>
                    </span>
                  ))}
                </span>
              )}
              {book.pages ? <span>{book.pages} pages</span> : null}
              {book.releaseDate && <span>{book.releaseDate.slice(0, 4)}</span>}
              {book.rating ? <span>★ {book.rating.toFixed(1)}</span> : null}
            </div>

            <BookActionBar book={book} user={user} />
            <AudiobookCompanionCard bookRef={book.ref} />
          </div>
        </div>
      </section>

      <div className="detail-grid">
        <section className="card stack">
          <h2>Description</h2>
          <p className="detail-desc">
            {book.description ?? 'No description available from the catalog provider.'}
          </p>
        </section>

        <section className="card kv">
          {book.series.length > 0 && (
            <>
              <div className="muted">Series</div>
              <div>
                {book.series.map((s, i) => (
                  <span key={s.title}>
                    {i > 0 ? ', ' : ''}
                    <a href={`#/list?kind=series&name=${encodeURIComponent(s.title)}`}>{s.title}</a>
                    {s.sequence ? ` #${s.sequence}` : ''}
                  </span>
                ))}
              </div>
            </>
          )}
          <div className="muted">Catalog ID</div>
          <div>
            <code>{book.ref}</code>
          </div>
          {book.isbn13 && (
            <>
              <div className="muted">ISBN-13</div>
              <div>{book.isbn13}</div>
            </>
          )}
          {book.isbn10 && (
            <>
              <div className="muted">ISBN-10</div>
              <div>{book.isbn10}</div>
            </>
          )}
          {book.publisher && (
            <>
              <div className="muted">Publisher</div>
              <div>{book.publisher}</div>
            </>
          )}
          {book.genres.length > 0 && (
            <>
              <div className="muted">Genres</div>
              <div className="row-actions">
                {book.genres.map((g) => (
                  <a
                    key={g}
                    href={`#/list?kind=genre&name=${encodeURIComponent(g)}`}
                    className="badge"
                  >
                    {g}
                  </a>
                ))}
              </div>
            </>
          )}
        </section>
      </div>
    </div>
  );
}
