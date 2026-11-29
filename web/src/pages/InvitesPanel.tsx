import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { createInvite, fetchInvites, revokeInvite, type CreatedInvite } from '../api/client.ts';

export function InvitesPanel() {
  const queryClient = useQueryClient();
  const [label, setLabel] = useState('');
  const [expiresInDays, setExpiresInDays] = useState(7);
  const [maxUses, setMaxUses] = useState('1');
  const [created, setCreated] = useState<CreatedInvite | null>(null);
  const [error, setError] = useState<string | null>(null);

  const invitesQuery = useQuery({
    queryKey: ['invites'],
    queryFn: ({ signal }) => fetchInvites(signal),
  });

  const createMutation = useMutation({
    mutationFn: () =>
      createInvite({
        label: label.trim() || null,
        expiresInDays,
        maxUses: maxUses === 'unlimited' ? null : Number(maxUses),
      }),
    onSuccess: (res) => {
      if (!res.ok) {
        setError(res.error.message);
        return;
      }
      setError(null);
      setLabel('');
      setCreated(res.data);
      void queryClient.invalidateQueries({ queryKey: ['invites'] });
    },
  });

  const revokeMutation = useMutation({
    mutationFn: (id: string) => revokeInvite(id),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: ['invites'] }),
  });

  const invites = invitesQuery.data?.ok ? invitesQuery.data.data.invites : [];
  const inviteUrl = created ? `${window.location.origin}/#/invite/${created.token}` : null;

  return (
    <section className="card stack">
      <div>
        <h2>Invite links</h2>
        <p className="muted">
          Share a one-time or limited link so household members can create an account.
        </p>
      </div>

      {error && (
        <div className="alert-error" role="alert">
          {error}
        </div>
      )}

      {inviteUrl && (
        <div className="alert-ok" role="status">
          <strong>Invite link created (copy now — shown once):</strong>
          <div className="copy-row">
            <code>{inviteUrl}</code>
            <button
              type="button"
              className="btn btn-ghost"
              onClick={() => void navigator.clipboard?.writeText(inviteUrl)}
            >
              Copy
            </button>
          </div>
        </div>
      )}

      <form
        className="inline-form"
        onSubmit={(e) => {
          e.preventDefault();
          createMutation.mutate();
        }}
      >
        <input
          type="text"
          placeholder="Label (optional, e.g. Mom)"
          value={label}
          onChange={(e) => setLabel(e.target.value)}
        />
        <select
          aria-label="Expiry"
          value={expiresInDays}
          onChange={(e) => setExpiresInDays(Number(e.target.value))}
        >
          <option value={1}>1 day</option>
          <option value={7}>7 days</option>
          <option value={30}>30 days</option>
        </select>
        <select aria-label="Uses" value={maxUses} onChange={(e) => setMaxUses(e.target.value)}>
          <option value="1">1 use</option>
          <option value="5">5 uses</option>
          <option value="unlimited">Unlimited</option>
        </select>
        <button type="submit" className="btn btn-primary" disabled={createMutation.isPending}>
          Create invite
        </button>
      </form>

      <div className="list">
        {invites.map((inv) => (
          <div key={inv.id} className="list-row">
            <div>
              <strong>{inv.label || 'Invite link'}</strong>
              <div className="muted small">
                {inv.usesCount} / {inv.maxUses ?? '∞'} used · expires{' '}
                {new Date(inv.expiresAt).toLocaleDateString()}
              </div>
            </div>
            <div className="row-actions">
              <span className={inv.isUsable ? 'badge badge-ok' : 'badge'}>
                {inv.isRevoked ? 'Revoked' : inv.isUsable ? 'Active' : 'Expired'}
              </span>
              {inv.isUsable && (
                <button
                  type="button"
                  className="btn btn-ghost"
                  onClick={() => revokeMutation.mutate(inv.id)}
                >
                  Revoke
                </button>
              )}
            </div>
          </div>
        ))}
      </div>
    </section>
  );
}
