import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  deleteUser,
  fetchUsers,
  updateUserAccess,
  type UserRole,
  type UserRow,
} from '../api/client.ts';
import { InvitesPanel } from './InvitesPanel.tsx';

export function UsersPage() {
  const queryClient = useQueryClient();
  const usersQuery = useQuery({
    queryKey: ['users'],
    queryFn: ({ signal }) => fetchUsers(signal),
  });

  const updateMutation = useMutation({
    mutationFn: (input: {
      id: string;
      role: UserRole;
      canRequest: boolean;
      autoApprove: boolean;
      manageRequests: boolean;
      isDisabled: boolean;
    }) =>
      updateUserAccess(input.id, {
        role: input.role,
        canRequest: input.canRequest,
        autoApprove: input.autoApprove,
        manageRequests: input.manageRequests,
        isDisabled: input.isDisabled,
      }),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: ['users'] }),
  });

  const deleteMutation = useMutation({
    mutationFn: (id: string) => deleteUser(id),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: ['users'] }),
  });

  const rows: readonly UserRow[] = usersQuery.data?.ok ? usersQuery.data.data.users : [];

  function togglePerm(
    row: UserRow,
    patch: Partial<{
      role: UserRole;
      canRequest: boolean;
      autoApprove: boolean;
      manageRequests: boolean;
      isDisabled: boolean;
    }>,
  ) {
    const u = row.user;
    const currentRole: UserRole =
      u.role === 'Admin' ? 'Admin' : u.role === 'Owner' ? 'Owner' : 'User';
    updateMutation.mutate({
      id: u.id,
      role: patch.role ?? currentRole,
      canRequest: patch.canRequest ?? u.canRequest,
      autoApprove: patch.autoApprove ?? u.autoApprove,
      manageRequests: patch.manageRequests ?? u.manageRequests,
      isDisabled: patch.isDisabled ?? u.isDisabled,
    });
  }

  return (
    <div className="stack-lg">
      <section className="card stack">
        <div>
          <h2>Household users</h2>
          <p className="muted">Manage roles, request permissions, and account access.</p>
        </div>

        <div className="list">
          {rows.map((row) => {
            const u = row.user;
            const isOwner = u.role === 'Owner';
            return (
              <div key={u.id} className="list-row user-row">
                <div>
                  <strong>{u.username}</strong> <span className="badge">{u.role}</span>
                  {u.isDisabled && <span className="badge badge-danger">Disabled</span>}
                  <div className="muted small">
                    {u.email ? `${u.email} · ` : ''}
                    {row.requestCount} requests ({row.availableCount} available)
                  </div>
                </div>
                {!isOwner && (
                  <div className="row-actions">
                    <label className="check">
                      <input
                        type="checkbox"
                        checked={u.isAdmin}
                        onChange={(e) =>
                          togglePerm(row, { role: e.target.checked ? 'Admin' : 'User' })
                        }
                      />
                      Admin
                    </label>
                    <label className="check">
                      <input
                        type="checkbox"
                        checked={u.autoApprove}
                        disabled={u.isAdmin}
                        onChange={(e) => togglePerm(row, { autoApprove: e.target.checked })}
                      />
                      Auto-approve
                    </label>
                    <label className="check">
                      <input
                        type="checkbox"
                        checked={u.manageRequests}
                        disabled={u.isAdmin}
                        onChange={(e) => togglePerm(row, { manageRequests: e.target.checked })}
                      />
                      Manage
                    </label>
                    <button
                      type="button"
                      className="btn btn-ghost"
                      onClick={() => togglePerm(row, { isDisabled: !u.isDisabled })}
                    >
                      {u.isDisabled ? 'Enable' : 'Disable'}
                    </button>
                    <button
                      type="button"
                      className="btn btn-danger"
                      onClick={() => deleteMutation.mutate(u.id)}
                    >
                      Delete
                    </button>
                  </div>
                )}
              </div>
            );
          })}
        </div>
      </section>

      <InvitesPanel />
    </div>
  );
}
