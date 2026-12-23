import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { usersApi } from './api'
import { AddUserModal } from './AddUserModal'
import { EditUserModal } from './EditUserModal'
import type { User } from './types'
import { FilterBar, SelectFilter, TextFilter } from '@/shared/components/FilterBar'
import { matches } from '@/shared/lib/matches'
import { notify } from '@/shared/lib/notify'

export function UsersPage() {
  const queryClient = useQueryClient()
  const [adding, setAdding] = useState(false)
  const [editing, setEditing] = useState<User | null>(null)
  const [name, setName] = useState('')
  const [username, setUsername] = useState('')
  const [roleChoice, setRoleChoice] = useState('')
  const addOpener = useRef<HTMLElement | null>(null)
  const editOpener = useRef<HTMLElement | null>(null)

  const users = useQuery({ queryKey: ['admin', 'users'], queryFn: usersApi.users })
  const all = users.data ?? []
  const roles = [...new Set(all.flatMap((user) => user.roles))].sort((a, b) => a.localeCompare(b))
  // An edit can leave nobody in the chosen role; the dropdown then shows, and means, "All roles" again.
  const role = roles.includes(roleChoice) ? roleChoice : ''
  const shown = all.filter(
    (user) => matches(user.fullName, name) && matches(user.username, username) && (role === '' || user.roles.includes(role)),
  )

  return (
    <div className="stack">
      <div className="row row--between">
        <h1>Users</h1>
        <button
          type="button"
          className="btn btn-primary"
          onClick={(event) => {
            addOpener.current = event.currentTarget
            setAdding(true)
          }}
        >
          Add user
        </button>
      </div>

      <FilterBar label="Filter users">
        <TextFilter id="users-name" label="Name" value={name} onChange={setName} />
        <TextFilter id="users-username" label="Username" value={username} onChange={setUsername} />
        <SelectFilter
          id="users-role"
          label="Role"
          value={role}
          onChange={setRoleChoice}
          options={[{ value: '', label: 'All roles' }, ...roles.map((value) => ({ value, label: value }))]}
        />
      </FilterBar>

      {users.isPending && <p role="status">Loading users…</p>}
      {users.isError && (
        <div role="alert" className="alert alert--error">
          Could not load users. Please try again.
        </div>
      )}
      {users.data && shown.length === 0 && <p>No users match.</p>}
      {shown.length > 0 && (
        <table className="users-table" aria-label="Users">
          <thead>
            <tr>
              <th scope="col">Name</th>
              <th scope="col">Username</th>
              <th scope="col">Role</th>
              <th scope="col">Status</th>
              <th scope="col" className="users-col--actions">
                <span className="sr-only">Actions</span>
              </th>
            </tr>
          </thead>
          <tbody>
            {shown.map((user) => (
              <tr key={user.id} className={user.isActive ? undefined : 'user-row--inactive'}>
                <th scope="row" data-label="Name">
                  {user.fullName}
                </th>
                <td data-label="Username" className="users-username">
                  {user.username}
                </td>
                <td data-label="Role">
                  {user.roles.map((role) => (
                    <span key={role} className="badge">
                      {role}
                    </span>
                  ))}
                </td>
                <td data-label="Status">
                  <span className="users-status">
                    <span className={`badge ${user.isActive ? 'badge--good' : 'badge--bad'}`}>{user.isActive ? 'Active' : 'Inactive'}</span>
                    {user.isLocked && <span className="badge badge--bad">Locked</span>}
                  </span>
                </td>
                <td className="users-cell--actions">
                  {user.canManage && (
                    <button
                      type="button"
                      className="btn"
                      aria-label={`Edit ${user.fullName}`}
                      onClick={(event) => {
                        editOpener.current = event.currentTarget
                        setEditing(user)
                      }}
                    >
                      Edit
                    </button>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}

      {adding && (
        <AddUserModal
          returnFocusTo={addOpener}
          onClose={() => setAdding(false)}
          onAdded={() => {
            setAdding(false)
            notify.success('User added.')
            void queryClient.invalidateQueries({ queryKey: ['admin', 'users'] })
          }}
        />
      )}

      {editing && (
        <EditUserModal
          key={editing.id}
          user={editing}
          returnFocusTo={editOpener}
          onClose={() => setEditing(null)}
          onSaved={() => {
            setEditing(null)
            notify.success('User saved.')
            void queryClient.invalidateQueries({ queryKey: ['admin'] })
          }}
        />
      )}
    </div>
  )
}
