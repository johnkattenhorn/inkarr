import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  fetchNotificationSettings,
  testNotificationChannel,
  updateNotificationSettings,
  type NotificationSettings,
} from '../api/client.ts';

type EventTogglesProps = {
  readonly notifyOnRequest: boolean;
  readonly notifyOnAvailable: boolean;
  readonly notifyOnFailed: boolean;
  readonly onRequestChange: (v: boolean) => void;
  readonly onAvailableChange: (v: boolean) => void;
  readonly onFailedChange: (v: boolean) => void;
};

function EventToggles({
  notifyOnRequest,
  notifyOnAvailable,
  notifyOnFailed,
  onRequestChange,
  onAvailableChange,
  onFailedChange,
}: EventTogglesProps) {
  return (
    <div className="row-actions">
      <label className="check">
        <input
          type="checkbox"
          checked={notifyOnRequest}
          onChange={(e) => onRequestChange(e.target.checked)}
        />
        On new request
      </label>
      <label className="check">
        <input
          type="checkbox"
          checked={notifyOnAvailable}
          onChange={(e) => onAvailableChange(e.target.checked)}
        />
        On eBook available
      </label>
      <label className="check">
        <input
          type="checkbox"
          checked={notifyOnFailed}
          onChange={(e) => onFailedChange(e.target.checked)}
        />
        On failure / stall
      </label>
    </div>
  );
}

type NotificationFormProps = {
  readonly initial: NotificationSettings;
};

function NotificationForm({ initial }: NotificationFormProps) {
  const queryClient = useQueryClient();
  const [discordEnabled, setDiscordEnabled] = useState(initial.discordEnabled);
  const [discordWebhook, setDiscordWebhook] = useState('');
  const [ntfyEnabled, setNtfyEnabled] = useState(initial.ntfyEnabled);
  const [ntfyAddress, setNtfyAddress] = useState(initial.ntfyAddress);
  const [ntfyTopic, setNtfyTopic] = useState(initial.ntfyTopic);
  const [ntfyToken, setNtfyToken] = useState('');
  const [notifyOnRequest, setNotifyOnRequest] = useState(initial.notifyOnRequest);
  const [notifyOnAvailable, setNotifyOnAvailable] = useState(initial.notifyOnAvailable);
  const [notifyOnFailed, setNotifyOnFailed] = useState(initial.notifyOnFailed);
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'err'; text: string } | null>(null);

  const saveMutation = useMutation({
    mutationFn: () =>
      updateNotificationSettings({
        discordEnabled,
        discordWebhookAddress: discordWebhook || null,
        clearDiscordWebhook: false,
        ntfyEnabled,
        ntfyAddress,
        ntfyTopic,
        ntfyToken: ntfyToken || null,
        clearNtfyToken: false,
        notifyOnRequest,
        notifyOnAvailable,
        notifyOnFailed,
      }),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setDiscordWebhook('');
      setNtfyToken('');
      setFeedback({ kind: 'ok', text: 'Notification settings saved.' });
      void queryClient.invalidateQueries({ queryKey: ['settings', 'notifications'] });
    },
  });

  const testMutation = useMutation({
    mutationFn: (channel: 'Discord' | 'ntfy') =>
      testNotificationChannel({
        channel,
        discordWebhookAddress: discordWebhook || null,
        ntfyAddress,
        ntfyTopic,
        ntfyToken: ntfyToken || null,
      }),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFeedback({ kind: 'ok', text: res.data.summary });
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
        <input
          type="checkbox"
          checked={discordEnabled}
          onChange={(e) => setDiscordEnabled(e.target.checked)}
        />
        Enable Discord Webhook alerts
      </label>

      <div className="row-actions">
        <label className="field">
          <span>
            Discord Webhook URL {initial.hasDiscordWebhook ? '(stored — leave blank to keep)' : ''}
          </span>
          <input
            type="password"
            placeholder="https://discord.com/api/webhooks/..."
            value={discordWebhook}
            onChange={(e) => setDiscordWebhook(e.target.value)}
          />
        </label>
        <button
          type="button"
          className="btn btn-ghost"
          disabled={testMutation.isPending}
          onClick={() => testMutation.mutate('Discord')}
        >
          Test Discord
        </button>
      </div>

      <label className="check">
        <input
          type="checkbox"
          checked={ntfyEnabled}
          onChange={(e) => setNtfyEnabled(e.target.checked)}
        />
        Enable ntfy push alerts
      </label>

      <div className="grid-2">
        <label className="field">
          <span>ntfy Server URL</span>
          <input
            type="url"
            placeholder="https://ntfy.sh"
            value={ntfyAddress}
            onChange={(e) => setNtfyAddress(e.target.value)}
          />
        </label>
        <label className="field">
          <span>ntfy Topic</span>
          <input
            type="text"
            placeholder="inkarr-ebooks"
            value={ntfyTopic}
            onChange={(e) => setNtfyTopic(e.target.value)}
          />
        </label>
      </div>

      <div className="row-actions">
        <label className="field">
          <span>Access token (optional {initial.hasNtfyToken ? '— stored' : ''})</span>
          <input type="password" value={ntfyToken} onChange={(e) => setNtfyToken(e.target.value)} />
        </label>
        <button
          type="button"
          className="btn btn-ghost"
          disabled={!ntfyTopic || testMutation.isPending}
          onClick={() => testMutation.mutate('ntfy')}
        >
          Test ntfy
        </button>
      </div>

      <EventToggles
        notifyOnRequest={notifyOnRequest}
        notifyOnAvailable={notifyOnAvailable}
        notifyOnFailed={notifyOnFailed}
        onRequestChange={setNotifyOnRequest}
        onAvailableChange={setNotifyOnAvailable}
        onFailedChange={setNotifyOnFailed}
      />

      <div className="row-actions">
        <button type="submit" className="btn btn-primary" disabled={saveMutation.isPending}>
          Save notifications
        </button>
      </div>
    </form>
  );
}

export function NotificationsSettingsPanel() {
  const query = useQuery({
    queryKey: ['settings', 'notifications'],
    queryFn: ({ signal }) => fetchNotificationSettings(signal),
  });

  return (
    <section className="card stack">
      <div>
        <h2>Notifications (Discord &amp; ntfy)</h2>
        <p className="muted">
          Receive alerts when household members request eBooks, when books arrive in your library,
          or when a download fails.
        </p>
      </div>
      {query.isPending ? (
        <p className="muted">Loading notification settings…</p>
      ) : query.data?.ok ? (
        <NotificationForm initial={query.data.data} />
      ) : (
        <div className="alert-error">Failed to load notification settings.</div>
      )}
    </section>
  );
}
