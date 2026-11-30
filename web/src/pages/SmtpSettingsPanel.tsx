import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  fetchSmtpSettings,
  testSmtpSettings,
  updateSmtpSettings,
  type SmtpSettings,
} from '../api/client.ts';

type SmtpFieldsProps = {
  readonly host: string;
  readonly port: string;
  readonly securityMode: string;
  readonly maxAttachmentMb: string;
  readonly username: string;
  readonly password: string;
  readonly hasPassword: boolean;
  readonly fromAddress: string;
  readonly fromName: string;
  readonly onHost: (value: string) => void;
  readonly onPort: (value: string) => void;
  readonly onSecurityMode: (value: string) => void;
  readonly onMaxAttachmentMb: (value: string) => void;
  readonly onUsername: (value: string) => void;
  readonly onPassword: (value: string) => void;
  readonly onFromAddress: (value: string) => void;
  readonly onFromName: (value: string) => void;
};

function SmtpServerFields(props: SmtpFieldsProps) {
  return (
    <>
      <div className="grid-2">
        <label className="field">
          <span>SMTP host</span>
          <input
            type="text"
            placeholder="smtp.example.com"
            value={props.host}
            onChange={(e) => props.onHost(e.target.value)}
          />
        </label>
        <label className="field">
          <span>Port</span>
          <input type="number" value={props.port} onChange={(e) => props.onPort(e.target.value)} />
        </label>
      </div>

      <div className="grid-2">
        <label className="field">
          <span>Security</span>
          <select value={props.securityMode} onChange={(e) => props.onSecurityMode(e.target.value)}>
            <option value="StartTls">STARTTLS (port 587)</option>
            <option value="SslOnConnect">SSL / TLS (port 465)</option>
            <option value="None">None (local relay)</option>
          </select>
        </label>
        <label className="field">
          <span>Max attachment size (MB, 1–50)</span>
          <input
            type="number"
            min={1}
            max={50}
            value={props.maxAttachmentMb}
            onChange={(e) => props.onMaxAttachmentMb(e.target.value)}
          />
        </label>
      </div>

      <div className="grid-2">
        <label className="field">
          <span>SMTP username</span>
          <input
            type="text"
            value={props.username}
            onChange={(e) => props.onUsername(e.target.value)}
          />
        </label>
        <label className="field">
          <span>SMTP password {props.hasPassword ? '(stored — leave blank to keep)' : ''}</span>
          <input
            type="password"
            value={props.password}
            onChange={(e) => props.onPassword(e.target.value)}
          />
        </label>
      </div>

      <div className="grid-2">
        <label className="field">
          <span>From email address</span>
          <input
            type="email"
            placeholder="inkarr@example.com"
            value={props.fromAddress}
            onChange={(e) => props.onFromAddress(e.target.value)}
          />
        </label>
        <label className="field">
          <span>From display name</span>
          <input
            type="text"
            value={props.fromName}
            onChange={(e) => props.onFromName(e.target.value)}
          />
        </label>
      </div>
    </>
  );
}

function SmtpForm({ initial }: { readonly initial: SmtpSettings }) {
  const queryClient = useQueryClient();
  const [enabled, setEnabled] = useState(initial.enabled);
  const [host, setHost] = useState(initial.host);
  const [port, setPort] = useState(String(initial.port));
  const [securityMode, setSecurityMode] = useState(initial.securityMode);
  const [username, setUsername] = useState(initial.username);
  const [password, setPassword] = useState('');
  const [fromAddress, setFromAddress] = useState(initial.fromAddress);
  const [fromName, setFromName] = useState(initial.fromName);
  const [maxAttachmentMb, setMaxAttachmentMb] = useState(String(initial.maxAttachmentMb));
  const [testRecipient, setTestRecipient] = useState('');
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'err'; text: string } | null>(null);

  const parsedPort = Number.parseInt(port, 10) || 587;
  const parsedMaxMb = Number.parseInt(maxAttachmentMb, 10) || 45;

  const saveMutation = useMutation({
    mutationFn: () =>
      updateSmtpSettings({
        enabled,
        host,
        port: parsedPort,
        securityMode,
        username,
        password: password || null,
        clearPassword: false,
        fromAddress,
        fromName,
        maxAttachmentMb: parsedMaxMb,
      }),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setPassword('');
      setFeedback({ kind: 'ok', text: 'SMTP delivery settings saved.' });
      void queryClient.invalidateQueries({ queryKey: ['settings', 'smtp'] });
      void queryClient.invalidateQueries({ queryKey: ['profile'] });
    },
  });

  const testMutation = useMutation({
    mutationFn: () =>
      testSmtpSettings({
        host,
        port: parsedPort,
        securityMode,
        username,
        password: password || null,
        fromAddress,
        fromName,
        maxAttachmentMb: parsedMaxMb,
        recipientAddress: testRecipient,
      }),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFeedback({ kind: 'ok', text: res.data.message });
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
        Enable Send to Kindle (SMTP email delivery)
      </label>

      <SmtpServerFields
        host={host}
        port={port}
        securityMode={securityMode}
        maxAttachmentMb={maxAttachmentMb}
        username={username}
        password={password}
        hasPassword={initial.hasPassword}
        fromAddress={fromAddress}
        fromName={fromName}
        onHost={setHost}
        onPort={setPort}
        onSecurityMode={setSecurityMode}
        onMaxAttachmentMb={setMaxAttachmentMb}
        onUsername={setUsername}
        onPassword={setPassword}
        onFromAddress={setFromAddress}
        onFromName={setFromName}
      />

      <div className="grid-2">
        <label className="field">
          <span>Test recipient email</span>
          <input
            type="email"
            placeholder="you@example.com"
            value={testRecipient}
            onChange={(e) => setTestRecipient(e.target.value)}
          />
        </label>
      </div>

      <div className="row-actions">
        <button type="submit" className="btn btn-primary" disabled={saveMutation.isPending}>
          Save SMTP settings
        </button>
        <button
          type="button"
          className="btn btn-ghost"
          disabled={!testRecipient || testMutation.isPending}
          onClick={() => testMutation.mutate()}
        >
          Send test email
        </button>
      </div>
    </form>
  );
}

export function SmtpSettingsPanel() {
  const query = useQuery({
    queryKey: ['settings', 'smtp'],
    queryFn: ({ signal }) => fetchSmtpSettings(signal),
  });

  return (
    <section className="card stack">
      <div>
        <h2>Email &amp; Delivery (SMTP / Send to Kindle)</h2>
        <p className="muted">
          Configure outbound SMTP so household members can send EPUB and PDF books straight to their
          Kindle apps and e-readers.
        </p>
      </div>
      {query.isPending ? (
        <p className="muted">Loading SMTP settings…</p>
      ) : query.data?.ok ? (
        <SmtpForm initial={query.data.data} />
      ) : (
        <div className="alert-error">Failed to load SMTP settings.</div>
      )}
    </section>
  );
}
