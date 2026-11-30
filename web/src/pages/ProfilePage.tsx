import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  fetchMyReaderProfile,
  revokeOpdsToken,
  rotateOpdsToken,
  updateMyReaderProfile,
  type EbookFormat,
  type ReaderProfile,
} from '../api/client.ts';

const EBOOK_FORMATS: readonly EbookFormat[] = ['Epub', 'Kepub', 'Azw3', 'Mobi', 'Pdf', 'Any'];

function parseFormat(value: string): EbookFormat {
  for (const fmt of EBOOK_FORMATS) {
    if (fmt === value) {
      return fmt;
    }
  }
  return 'Epub';
}

function OpdsSection({ profile }: { readonly profile: ReaderProfile }) {
  const queryClient = useQueryClient();
  const [freshToken, setFreshToken] = useState<string | null>(null);
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'err'; text: string } | null>(null);
  const opdsUrl = `${window.location.origin}/opds`;

  const rotateMutation = useMutation({
    mutationFn: () => rotateOpdsToken(),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFreshToken(res.data.token);
      setFeedback({
        kind: 'ok',
        text: 'New OPDS token generated. Copy it now — it will not be shown again.',
      });
      void queryClient.invalidateQueries({ queryKey: ['profile'] });
    },
  });

  const revokeMutation = useMutation({
    mutationFn: () => revokeOpdsToken(),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFreshToken(null);
      setFeedback({ kind: 'ok', text: 'OPDS token revoked.' });
      void queryClient.invalidateQueries({ queryKey: ['profile'] });
    },
  });

  return (
    <section className="card stack">
      <div>
        <h2>OPDS 1.2 Feed (Tablet &amp; Mobile Apps)</h2>
        <p className="muted">
          Connect native e-reader apps directly to Inkarr to browse your requested books and full
          library offline.
        </p>
      </div>

      {feedback && (
        <div className={feedback.kind === 'ok' ? 'alert-ok' : 'alert-error'} role="status">
          {feedback.text}
        </div>
      )}

      <div className="kv">
        <div className="muted">OPDS URL</div>
        <div>
          <code>{opdsUrl}</code>
        </div>
        <div className="muted">Username</div>
        <div>
          <code>{profile.username}</code>
        </div>
        <div className="muted">Token status</div>
        <div>
          {profile.hasOpdsToken
            ? `Active${profile.opdsTokenCreatedAt ? ` (created ${profile.opdsTokenCreatedAt.slice(0, 10)})` : ''}`
            : 'Not generated'}
        </div>
      </div>

      {freshToken && (
        <div className="status-panel stack" role="region" aria-label="New OPDS token">
          <strong>One-time OPDS Password / Token</strong>
          <code>{freshToken}</code>
          <span className="muted small">
            Paste this as the password in your OPDS reader app alongside username{' '}
            <code>{profile.username}</code>. It will disappear when you leave this page.
          </span>
        </div>
      )}

      <div className="row-actions">
        <button
          type="button"
          className="btn btn-primary"
          disabled={rotateMutation.isPending || revokeMutation.isPending}
          onClick={() => rotateMutation.mutate()}
        >
          {profile.hasOpdsToken ? 'Rotate OPDS token' : 'Generate OPDS token'}
        </button>
        {profile.hasOpdsToken && (
          <button
            type="button"
            className="btn btn-ghost"
            disabled={rotateMutation.isPending || revokeMutation.isPending}
            onClick={() => revokeMutation.mutate()}
          >
            Revoke token
          </button>
        )}
      </div>

      <div className="muted small stack">
        <strong>Quick setup on tablet &amp; mobile:</strong>
        <span>
          iPad / iPhone (Yomu, Panels, MapleRead, Readest): Add OPDS Catalog → paste{' '}
          <code>{opdsUrl}</code> → enter username <code>{profile.username}</code> and your OPDS
          token.
        </span>
        <span>
          Android / Boox (KOReader, Moon+ Reader, PocketBook): Add OPDS / Net Library → paste{' '}
          <code>{opdsUrl}</code> → authenticate with HTTP Basic credentials.
        </span>
      </div>
    </section>
  );
}

function PreferencesForm({ profile }: { readonly profile: ReaderProfile }) {
  const queryClient = useQueryClient();
  const [preferredFormat, setPreferredFormat] = useState<EbookFormat>(profile.preferredFormat);
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'err'; text: string } | null>(null);

  const saveMutation = useMutation({
    mutationFn: () =>
      updateMyReaderProfile({
        preferredFormat,
        autoSendToKindle: profile.autoSendToKindle,
        updateKindleSettings: false,
      }),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFeedback({ kind: 'ok', text: 'Reader preferences saved.' });
      void queryClient.invalidateQueries({ queryKey: ['profile'] });
      void queryClient.invalidateQueries({ queryKey: ['system', 'status'] });
    },
  });

  return (
    <form
      className="card stack"
      onSubmit={(e) => {
        e.preventDefault();
        saveMutation.mutate();
      }}
    >
      <div>
        <h2>Reading Preferences</h2>
        <p className="muted">Default format selected when you request a new eBook.</p>
      </div>

      {feedback && (
        <div className={feedback.kind === 'ok' ? 'alert-ok' : 'alert-error'} role="status">
          {feedback.text}
        </div>
      )}

      <label className="field">
        <span>Preferred eBook format</span>
        <select
          value={preferredFormat}
          onChange={(e) => setPreferredFormat(parseFormat(e.target.value))}
        >
          {EBOOK_FORMATS.map((fmt) => (
            <option key={fmt} value={fmt}>
              {fmt}
            </option>
          ))}
        </select>
      </label>

      <div className="row-actions">
        <button type="submit" className="btn btn-primary" disabled={saveMutation.isPending}>
          Save preferences
        </button>
      </div>
    </form>
  );
}

function KindleSection({ profile }: { readonly profile: ReaderProfile }) {
  const queryClient = useQueryClient();
  const [kindleEmail, setKindleEmail] = useState(profile.kindleEmail ?? '');
  const [autoSend, setAutoSend] = useState(profile.autoSendToKindle);
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'err'; text: string } | null>(null);

  const saveMutation = useMutation({
    mutationFn: () =>
      updateMyReaderProfile({
        preferredFormat: profile.preferredFormat,
        kindleEmail: kindleEmail.trim() || null,
        autoSendToKindle: autoSend,
        updateKindleSettings: true,
      }),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFeedback({ kind: 'ok', text: 'Send to Kindle settings saved.' });
      void queryClient.invalidateQueries({ queryKey: ['profile'] });
    },
  });

  return (
    <form
      className="card stack"
      onSubmit={(e) => {
        e.preventDefault();
        saveMutation.mutate();
      }}
    >
      <div>
        <h2>Send to Kindle</h2>
        <p className="muted">
          Deliver EPUB and PDF books straight to your Kindle app on iPad, phone, or e-reader.
        </p>
      </div>

      {!profile.smtpEnabled && (
        <div className="muted small">
          SMTP email delivery is not enabled yet. Ask your Inkarr administrator to configure{' '}
          <strong>Settings → Email &amp; Delivery (SMTP)</strong>.
        </div>
      )}

      {profile.smtpEnabled && profile.smtpFromAddress && (
        <div className="muted small">
          Add <code>{profile.smtpFromAddress}</code> to your Amazon{' '}
          <strong>Approved Personal Document E-mail List</strong> so Amazon accepts deliveries.
        </div>
      )}

      {feedback && (
        <div className={feedback.kind === 'ok' ? 'alert-ok' : 'alert-error'} role="status">
          {feedback.text}
        </div>
      )}

      <label className="field">
        <span>Kindle email address</span>
        <input
          type="email"
          placeholder="yourname@kindle.com"
          value={kindleEmail}
          onChange={(e) => setKindleEmail(e.target.value)}
        />
      </label>

      <label className="check">
        <input
          type="checkbox"
          checked={autoSend}
          disabled={!kindleEmail.trim()}
          onChange={(e) => setAutoSend(e.target.checked)}
        />
        Automatically send completed requests to my Kindle
      </label>

      <div className="row-actions">
        <button type="submit" className="btn btn-primary" disabled={saveMutation.isPending}>
          Save Kindle settings
        </button>
      </div>
    </form>
  );
}

export function ProfilePage() {
  const query = useQuery({
    queryKey: ['profile'],
    queryFn: ({ signal }) => fetchMyReaderProfile(signal),
  });

  if (query.isPending) {
    return <p className="muted">Loading reader profile…</p>;
  }

  if (!query.data?.ok) {
    return <div className="alert-error">Failed to load reader profile.</div>;
  }

  return (
    <div className="stack-lg">
      <h1>My Reader</h1>
      <PreferencesForm profile={query.data.data} />
      <KindleSection profile={query.data.data} />
      <OpdsSection profile={query.data.data} />
    </div>
  );
}
