import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { usersApi } from './api'
import { ApiError } from '@/shared/api/client'
import { EditUserModal } from './EditUserModal'
import type { CreateUserInput, User } from './types'
import { Field, firstError } from '@/shared/components/Field'

const emptyForm: CreateUserInput = { username: '', fullName: '', password: '', role: 'Staff' }
const fieldKeys = ['username', 'fullName', 'password', 'role']
const fallbackMessage = 'Could not add the user.'

/** Field errors the form can render, or a form-level message so a failure is never silent. */
function toErrors(error: unknown): Record<string, string[]> {
  if (!(error instanceof ApiError)) return { form: [fallbackMessage] }
  if (error.status === 400 && fieldKeys.some((key) => firstError(error.errors, key))) return error.errors
  const serverMessage = Object.values(error.errors).flat()[0]
  return { form: [serverMessage || error.message || fallbackMessage] }
}

export function UsersPage() {
  const queryClient = useQueryClient()
  const [form, setForm] = useState<CreateUserInput>(emptyForm)
  const [errors, setErrors] = useState<Record<string, string[]>>({})
  const [added, setAdded] = useState(false)
  const [editing, setEditing] = useState<User | null>(null)
  const editOpener = useRef<HTMLElement | null>(null)

  const users = useQuery({ queryKey: ['admin', 'users'], queryFn: usersApi.users })

  const create = useMutation({
    mutationFn: usersApi.createUser,
    // The request (including the new user's password) must not linger in react-query state after it succeeds:
    // gcTime 0 drops the mutation from the cache once nothing observes it, and reset() releases this observer.
    gcTime: 0,
    onSuccess: async () => {
      create.reset()
      setForm(emptyForm)
      setErrors({})
      setAdded(true)
      await queryClient.invalidateQueries({ queryKey: ['admin', 'users'] })
    },
    onError: (error) => {
      setAdded(false)
      setErrors(toErrors(error))
    },
  })

  function onSubmit(event: FormEvent) {
    event.preventDefault()
    setAdded(false)
    setErrors({})
    create.mutate({ ...form, username: form.username.trim(), fullName: form.fullName.trim() })
  }

  const set = (key: keyof CreateUserInput) => (event: { target: { value: string } }) =>
    setForm((current) => ({ ...current, [key]: event.target.value }))

  return (
    <div className="stack">
      <h1>Users</h1>

      {users.isPending && <p role="status">Loading users…</p>}
      {users.isError && (
        <div role="alert" className="alert alert--error">
          Could not load users. Please try again.
        </div>
      )}
      {users.data && (
        <ul className="stack" aria-label="Users">
          {users.data.map((user) => (
            <li key={user.id} className={`card row row--between${user.isActive ? '' : ' user-row--inactive'}`}>
              <span>
                <strong>{user.fullName}</strong> <span className="muted">{user.username}</span>
              </span>
              <span className="row">
                {user.roles.map((role) => (
                  <span key={role} className="badge">
                    {role}
                  </span>
                ))}
                <span className={`badge ${user.isActive ? 'badge--good' : 'badge--bad'}`}>{user.isActive ? 'Active' : 'Inactive'}</span>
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
              </span>
            </li>
          ))}
        </ul>
      )}

      {editing && (
        <EditUserModal
          key={editing.id}
          user={editing}
          returnFocusTo={editOpener}
          onClose={() => setEditing(null)}
          onSaved={() => {
            setEditing(null)
            void queryClient.invalidateQueries({ queryKey: ['admin'] })
          }}
        />
      )}

      <form className="card stack" onSubmit={onSubmit} noValidate>
        <h2>Add a user</h2>
        {added && (
          <div role="status" className="alert alert--success">
            User added.
          </div>
        )}
        {firstError(errors, 'form') && (
          <div role="alert" className="alert alert--error">
            {firstError(errors, 'form')}
          </div>
        )}
        <div className="form-grid form-grid--2">
          <Field id="fullName" label="Full name" error={firstError(errors, 'fullName')}>
            <input id="fullName" autoComplete="off" value={form.fullName} onChange={set('fullName')} />
          </Field>
          <Field id="userUsername" label="Username" error={firstError(errors, 'username')}>
            <input id="userUsername" autoComplete="off" autoCapitalize="none" spellCheck={false} value={form.username} onChange={set('username')} />
          </Field>
          <Field id="userPassword" label="Password" error={firstError(errors, 'password')}>
            <input id="userPassword" type="password" autoComplete="new-password" value={form.password} onChange={set('password')} />
          </Field>
          <Field id="userRole" label="Role" error={firstError(errors, 'role')}>
            <select id="userRole" value={form.role} onChange={set('role')}>
              <option value="Staff">Staff</option>
              <option value="Investor">Investor</option>
            </select>
          </Field>
        </div>
        <button type="submit" className="btn btn-primary" disabled={create.isPending}>
          Add user
        </button>
      </form>
    </div>
  )
}
