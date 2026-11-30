import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  fetchOidcSettings,
  testOidcSettings,
  updateOidcSettings,
  type OidcSettings,
} from '../api/client.ts';
import { CatalogSettingsPanel } from './CatalogSettingsPanel.tsx';
import { ChaptarrSettingsPanel } from './ChaptarrSettingsPanel.tsx';
import { DownloadClientsSettingsPanel } from './DownloadClientsSettingsPanel.tsx';
import { IndexersSettingsPanel } from './IndexersSettingsPanel.tsx';
import { LibrarySettingsPanel } from './LibrarySettingsPanel.tsx';
import { LogViewerPanel } from './LogViewerPanel.tsx';
import { NotificationsSettingsPanel } from './NotificationsSettingsPanel.tsx';
import { SmtpSettingsPanel } from './SmtpSettingsPanel.tsx';
import { SpokarrSettingsPanel } from './SpokarrSettingsPanel.tsx';

type OidcFormProps = {
  readonly initial: OidcSettings;
};

function OidcForm({ initial }: OidcFormProps) {
  const queryClient = useQueryClient();
  const [enabled, setEnabled] = useState(initial.enabled);
  const [issuer, setIssuer] = useState(initial.issuer);
  const [clientId, setClientId] = useState(initial.clientId);
  const [clientSecret, setClientSecret] = useState('');
  const [buttonLabel, setButtonLabel] = useState(initial.buttonLabel);
  const [usernameClaim, setUsernameClaim] = useState(initial.usernameClaim);
  const [hidePasswordForm, setHidePasswordForm] = useState(initial.hidePasswordForm);
  const [autoLaunch, setAutoLaunch] = useState(initial.autoLaunch);
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'err'; text: string } | null>(null);

  const callbackUrl = `${window.location.origin}/api/auth/oidc/callback`;

  const saveMutation = useMutation({
    mutationFn: () =>
      updateOidcSettings({
        enabled,
        issuer,
        clientId,
        clientSecret: clientSecret || null,
        clearClientSecret: false,
        buttonLabel,
        usernameClaim,
        hidePasswordForm,
        autoLaunch,
      }),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setClientSecret('');
      setFeedback({ kind: 'ok', text: 'OIDC settings saved.' });
      void queryClient.invalidateQueries({ queryKey: ['settings', 'oidc'] });
      void queryClient.invalidateQueries({ queryKey: ['system', 'status'] });
    },
  });

  const testMutation = useMutation({
    mutationFn: () => testOidcSettings(issuer),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFeedback({ kind: 'ok', text: `Discovery succeeded for ${res.data.discoveredIssuer}` });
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
      <div className="muted small">
        Redirect URI: <code>{callbackUrl}</code>
      </div>

      {feedback && (
        <div className={feedback.kind === 'ok' ? 'alert-ok' : 'alert-error'} role="status">
          {feedback.text}
        </div>
      )}

      <label className="check">
        <input type="checkbox" checked={enabled} onChange={(e) => setEnabled(e.target.checked)} />
        Enable Single Sign-On (OIDC)
      </label>

      <label className="field">
        <span>Issuer URL</span>
        <input
          type="url"
          placeholder="https://auth.example.com/application/o/inkarr/"
          value={issuer}
          onChange={(e) => setIssuer(e.target.value)}
        />
      </label>

      <div className="grid-2">
        <label className="field">
          <span>Client ID</span>
          <input type="text" value={clientId} onChange={(e) => setClientId(e.target.value)} />
        </label>
        <label className="field">
          <span>
            Client secret{' '}
            {initial.hasClientSecret ? '(stored — leave blank to keep)' : '(optional)'}
          </span>
          <input
            type="password"
            value={clientSecret}
            onChange={(e) => setClientSecret(e.target.value)}
          />
        </label>
      </div>

      <div className="grid-2">
        <label className="field">
          <span>Sign-in button label</span>
          <input type="text" value={buttonLabel} onChange={(e) => setButtonLabel(e.target.value)} />
        </label>
        <label className="field">
          <span>Username claim</span>
          <input
            type="text"
            value={usernameClaim}
            onChange={(e) => setUsernameClaim(e.target.value)}
          />
        </label>
      </div>

      <div className="row-actions">
        <label className="check">
          <input
            type="checkbox"
            checked={hidePasswordForm}
            onChange={(e) => setHidePasswordForm(e.target.checked)}
          />
          Hide password form behind a link
        </label>
        <label className="check">
          <input
            type="checkbox"
            checked={autoLaunch}
            onChange={(e) => setAutoLaunch(e.target.checked)}
          />
          Auto-redirect to provider (bypass with ?autoLaunch=0)
        </label>
      </div>

      <div className="row-actions">
        <button type="submit" className="btn btn-primary" disabled={saveMutation.isPending}>
          Save OIDC settings
        </button>
        <button
          type="button"
          className="btn btn-ghost"
          disabled={!issuer || testMutation.isPending}
          onClick={() => testMutation.mutate()}
        >
          Test discovery
        </button>
      </div>
    </form>
  );
}

export function SettingsPage() {
  const oidcQuery = useQuery({
    queryKey: ['settings', 'oidc'],
    queryFn: ({ signal }) => fetchOidcSettings(signal),
  });

  return (
    <div className="stack-lg">
      <ChaptarrSettingsPanel />
      <IndexersSettingsPanel />
      <DownloadClientsSettingsPanel />
      <LibrarySettingsPanel />
      <SpokarrSettingsPanel />
      <CatalogSettingsPanel />
      <NotificationsSettingsPanel />
      <SmtpSettingsPanel />
      <section className="card stack">
        <div>
          <h2>Single Sign-On (OIDC)</h2>
          <p className="muted">
            Connect Authentik, Authelia, Pocket ID, or Keycloak. Matched users must already have an
            Inkarr account.
          </p>
        </div>

        {oidcQuery.isPending ? (
          <p className="muted">Loading settings…</p>
        ) : oidcQuery.data?.ok ? (
          <OidcForm initial={oidcQuery.data.data} />
        ) : (
          <div className="alert-error">Failed to load OIDC settings.</div>
        )}
      </section>
      <LogViewerPanel />
    </div>
  );
}
