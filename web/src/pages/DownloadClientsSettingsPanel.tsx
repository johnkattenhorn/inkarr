import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  fetchDownloadClients,
  testDownloadClient,
  updateDownloadClient,
  type DownloadClientDto,
} from '../api/client.ts';

const CLIENT_LABELS: Record<string, string> = {
  sabnzbd: 'SABnzbd (Usenet)',
  qbittorrent: 'qBittorrent (Torrent)',
  nzbget: 'NZBGet (Usenet)',
  transmission: 'Transmission (Torrent)',
  deluge: 'Deluge (Torrent)',
};

type ClientEditorProps = {
  readonly client: DownloadClientDto;
};

function ClientEditor({ client }: ClientEditorProps) {
  const queryClient = useQueryClient();
  const [enabled, setEnabled] = useState(client.enabled);
  const [priority, setPriority] = useState(String(client.priority));
  const [serverAddress, setServerAddress] = useState(client.serverAddress);
  const [username, setUsername] = useState(client.username);
  const [secret, setSecret] = useState('');
  const [category, setCategory] = useState(client.category);
  const [pathFrom, setPathFrom] = useState(client.pathFrom);
  const [pathTo, setPathTo] = useState(client.pathTo);
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'err'; text: string } | null>(null);

  const usesApiKey = client.clientKind === 'sabnzbd';

  const saveMutation = useMutation({
    mutationFn: () =>
      updateDownloadClient({
        clientKind: client.clientKind,
        enabled,
        priority: Number.parseInt(priority, 10) || 1,
        serverAddress,
        username,
        secret: secret || null,
        clearSecret: false,
        category,
        pathFrom,
        pathTo,
      }),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setSecret('');
      setFeedback({
        kind: 'ok',
        text: `${CLIENT_LABELS[client.clientKind] ?? client.clientKind} saved.`,
      });
      void queryClient.invalidateQueries({ queryKey: ['settings', 'downloads'] });
    },
  });

  const testMutation = useMutation({
    mutationFn: () =>
      testDownloadClient({
        clientKind: client.clientKind,
        serverAddress,
        username,
        secret: secret || null,
        category,
      }),
    onSuccess: (res) => {
      if (!res.ok) {
        setFeedback({ kind: 'err', text: res.error.message });
        return;
      }
      setFeedback({ kind: 'ok', text: res.data.result.summary });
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

      <div className="row-actions">
        <label className="check">
          <input type="checkbox" checked={enabled} onChange={(e) => setEnabled(e.target.checked)} />
          Enable {CLIENT_LABELS[client.clientKind] ?? client.clientKind}
        </label>
        <span className="badge">{client.protocol}</span>
      </div>

      <div className="grid-2">
        <label className="field">
          <span>Server URL</span>
          <input
            type="url"
            placeholder="http://client:8080"
            value={serverAddress}
            onChange={(e) => setServerAddress(e.target.value)}
          />
        </label>
        <label className="field">
          <span>Category / label</span>
          <input type="text" value={category} onChange={(e) => setCategory(e.target.value)} />
        </label>
      </div>

      <div className="grid-2">
        {!usesApiKey && (
          <label className="field">
            <span>Username (optional)</span>
            <input type="text" value={username} onChange={(e) => setUsername(e.target.value)} />
          </label>
        )}
        <label className="field">
          <span>
            {usesApiKey ? 'API key' : 'Password'} {client.hasSecret ? '(stored)' : ''}
          </span>
          <input type="password" value={secret} onChange={(e) => setSecret(e.target.value)} />
        </label>
        <label className="field">
          <span>Priority (lower wins)</span>
          <input
            type="number"
            min={1}
            max={100}
            value={priority}
            onChange={(e) => setPriority(e.target.value)}
          />
        </label>
      </div>

      <div className="grid-2">
        <label className="field">
          <span>Remote path prefix (client)</span>
          <input
            type="text"
            placeholder="/downloads"
            value={pathFrom}
            onChange={(e) => setPathFrom(e.target.value)}
          />
        </label>
        <label className="field">
          <span>Local path prefix (Inkarr)</span>
          <input
            type="text"
            placeholder="/downloads"
            value={pathTo}
            onChange={(e) => setPathTo(e.target.value)}
          />
        </label>
      </div>

      <div className="row-actions">
        <button type="submit" className="btn btn-primary" disabled={saveMutation.isPending}>
          Save client
        </button>
        <button
          type="button"
          className="btn btn-ghost"
          disabled={!serverAddress || testMutation.isPending}
          onClick={() => testMutation.mutate()}
        >
          Test connection
        </button>
      </div>
    </form>
  );
}

export function DownloadClientsSettingsPanel() {
  const [selectedKind, setSelectedKind] = useState('sabnzbd');
  const query = useQuery({
    queryKey: ['settings', 'downloads'],
    queryFn: ({ signal }) => fetchDownloadClients(signal),
  });

  const clients = query.data?.ok ? query.data.data.clients : [];
  const active = clients.find((c) => c.clientKind === selectedKind) ?? clients[0];

  return (
    <section className="card stack">
      <div>
        <h2>Download Clients (Usenet &amp; Torrent)</h2>
        <p className="muted">
          Used for direct Prowlarr/Newznab grabs and standalone mode. Completed eBooks are imported
          safely into your mounted library directory.
        </p>
      </div>

      {query.isPending ? (
        <p className="muted">Loading download clients…</p>
      ) : !query.data?.ok ? (
        <div className="alert-error">Failed to load download client settings.</div>
      ) : (
        <>
          <div className="row-actions" role="tablist" aria-label="Download clients">
            {clients.map((c) => (
              <button
                key={c.clientKind}
                type="button"
                role="tab"
                aria-selected={active?.clientKind === c.clientKind}
                className={
                  active?.clientKind === c.clientKind ? 'btn btn-primary' : 'btn btn-ghost'
                }
                onClick={() => setSelectedKind(c.clientKind)}
              >
                {c.clientKind} {c.enabled ? '●' : ''}
              </button>
            ))}
          </div>
          {active && <ClientEditor key={active.clientKind} client={active} />}
        </>
      )}
    </section>
  );
}
