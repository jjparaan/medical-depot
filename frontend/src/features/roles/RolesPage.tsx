import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import type { FormEvent, MouseEvent } from 'react'
import { DeleteRoleModal } from './DeleteRoleModal'
import { rolesApi } from './api'
import { RoleNameModal } from './RoleNameModal'
import { ApiError } from '@/shared/api/client'
import type { PermissionInfo, RoleAccess, RoleUpdate, RolesMatrix } from './types'
import type { PermissionKey } from '@/features/auth'
import { useAuth } from '@/features/auth'
import { firstError } from '@/shared/components/Field'
import { splitErrors } from '@/shared/lib/formErrors'
import { useMediaQuery } from '@/shared/lib/useMediaQuery'

const ROLES_KEY = ['admin', 'roles']
/** The access matrix needs a role column plus seven module columns; below this each role becomes a card. Keep in step with the roles section of global.css. */
const WIDE_QUERY = '(min-width: 900px)'

const plural = (count: number, one: string, many: string) => `${count} ${count === 1 ? one : many}`
const usersLabel = (count: number) => plural(count, 'user', 'users')
/** Role names may contain spaces, which an id cannot, so ids follow the role's place in the list. They only link elements on this page. */
const roleDomId = (index: number) => `role-${index}`
const errorId = (index: number) => `${roleDomId(index)}-error`
/** The note shown while unsaved edits keep Add, Rename and Delete disabled. */
const ACTIONS_HINT_ID = 'roles-actions-hint'

type Dialog = { kind: 'add' } | { kind: 'rename'; role: RoleAccess } | { kind: 'delete'; role: RoleAccess }

const sameSet = (a: PermissionKey[], b: PermissionKey[]) => a.length === b.length && a.every((key) => b.includes(key))

export function RolesPage() {
  const queryClient = useQueryClient()
  const { user, refreshUser } = useAuth()
  const wide = useMediaQuery(WIDE_QUERY)
  // Only roles with unsaved edits have a draft: the full list of permissions that role should end up with.
  const [drafts, setDrafts] = useState<Record<string, PermissionKey[]>>({})
  const [roleErrors, setRoleErrors] = useState<Record<string, string>>({})
  const [formError, setFormError] = useState<string | null>(null)
  const [status, setStatus] = useState<string | null>(null)
  const [dialog, setDialog] = useState<Dialog | null>(null)
  const opener = useRef<HTMLElement | null>(null)

  const matrix = useQuery({ queryKey: ROLES_KEY, queryFn: rolesApi.roles })

  const granted = (role: RoleAccess) => drafts[role.name] ?? role.permissions
  const roleChanged = (role: RoleAccess) => drafts[role.name] !== undefined && !sameSet(drafts[role.name], role.permissions)
  const cellChanged = (role: RoleAccess, key: PermissionKey) =>
    drafts[role.name] !== undefined && drafts[role.name].includes(key) !== role.permissions.includes(key)

  const changedRoles = (matrix.data?.roles ?? []).filter((role) => !role.locked && roleChanged(role))

  const save = useMutation({
    mutationFn: (roles: RoleUpdate[]) => rolesApi.updateRoles(roles),
    onSuccess: (updated, sent) => {
      queryClient.setQueryData<RolesMatrix>(ROLES_KEY, updated)
      setDrafts({})
      setRoleErrors({})
      setFormError(null)
      setStatus(`Saved ${plural(sent.length, 'role', 'roles')}.`)
      // The menu follows the signed-in user's own grants, so re-read them when one of their roles changed.
      if (user && sent.some((role) => user.roles.includes(role.name))) void refreshUser()
    },
    onError: (error, sent) => {
      setStatus(null)
      if (error instanceof ApiError && error.status === 409) {
        // Another administrator saved first. Keep the edits on screen, but bring in what is stored now so the marks show the real
        // differences and a retry does not blindly overwrite their change.
        setRoleErrors({})
        setFormError('Someone else changed roles. Review and save again.')
        void queryClient.refetchQueries({ queryKey: ROLES_KEY })
        return
      }
      // The server reports errors by position in the request, which is the list of changed roles we sent.
      const keys = sent.flatMap((_, index) => [`roles[${index}].name`, `roles[${index}].permissions`])
      const { fieldErrors, formMessage } = splitErrors(error, keys, 'Could not save the roles. Please try again.')
      const next: Record<string, string> = {}
      sent.forEach((role, index) => {
        const message = firstError(fieldErrors, `roles[${index}].name`) ?? firstError(fieldErrors, `roles[${index}].permissions`)
        if (message) next[role.name] = message
      })
      setRoleErrors(next)
      setFormError(formMessage)
    },
  })
  const saving = save.isPending

  function toggle(role: RoleAccess, permissions: PermissionInfo[], key: PermissionKey, checked: boolean) {
    if (role.locked || saving || permissions.find((p) => p.key === key)?.superAdminOnly) return
    const wanted = granted(role).filter((k) => k !== key).concat(checked ? [key] : [])
    // Registry order, so the draft compares and saves the same way whatever order the boxes were ticked in.
    const next = permissions.map((p) => p.key).filter((k) => wanted.includes(k))
    setDrafts((current) => {
      const rest = { ...current }
      if (sameSet(next, role.permissions)) delete rest[role.name]
      else rest[role.name] = next
      return rest
    })
    setRoleErrors((current) => {
      const rest = { ...current }
      delete rest[role.name]
      return rest
    })
    setFormError(null)
    setStatus(null)
  }

  function discard() {
    setDrafts({})
    setRoleErrors({})
    setFormError(null)
    setStatus(null)
  }

  function onSubmit(event: FormEvent) {
    event.preventDefault()
    if (saving || changedRoles.length === 0) return
    setStatus(null)
    setFormError(null)
    setRoleErrors({})
    save.mutate(changedRoles.map((role) => ({ name: role.name, permissions: drafts[role.name] })))
  }

  const dirty = changedRoles.length > 0
  const data = matrix.data

  /** Add, rename and delete apply at once and drafts are keyed by role name, so they wait until nothing is unsaved. */
  const canChangeRoles = !dirty && !saving

  function openDialog(next: Dialog, event: { currentTarget: HTMLElement }) {
    opener.current = event.currentTarget
    setStatus(null)
    setDialog(next)
  }

  function onRolesChanged(updated: RolesMatrix, message: string) {
    queryClient.setQueryData<RolesMatrix>(ROLES_KEY, updated)
    setDialog(null)
    setRoleErrors({})
    setStatus(message)
    // The Users forms offer the roles this page lists.
    void queryClient.invalidateQueries({ queryKey: ['admin', 'users'] })
  }

  return (
    <div className="stack">
      <h1>Roles</h1>
      <p className="muted">
        Choose which modules each role can open. Changes apply immediately. SuperAdmin always has full access and cannot be
        changed.
      </p>

      {matrix.isPending && <p role="status">Loading roles…</p>}
      {matrix.isError && (
        <div role="alert" className="alert alert--error">
          Could not load roles. Please try again.
        </div>
      )}

      {data && (
        <form className="stack" onSubmit={onSubmit} noValidate>
          <div className="roles-toolbar">
            <button type="button" className="btn" onClick={(event) => openDialog({ kind: 'add' }, event)}
              disabled={!canChangeRoles}
              aria-describedby={canChangeRoles ? undefined : ACTIONS_HINT_ID}
            >
              Add role
            </button>
            <button type="button" className="btn" onClick={discard} disabled={!dirty || saving}>
              Discard
            </button>
            <button type="submit" className="btn btn-primary" disabled={!dirty || saving}>
              Save
            </button>
          </div>
          {dirty && (
            <p className="muted" id={ACTIONS_HINT_ID}>
              Save or discard your changes before adding, renaming or deleting roles.
            </p>
          )}

          {status && (
            <div role="status" className="alert alert--success">
              {status}
            </div>
          )}
          {formError && (
            <div role="alert" className="alert alert--error">
              {formError}
            </div>
          )}
          {Object.keys(roleErrors).length > 0 && (
            <ul className="roles-errors" aria-label="Role errors">
              {data.roles.map((role, index) =>
                roleErrors[role.name] ? (
                  <li key={role.name} id={errorId(index)} className="field-error">
                    {role.name}: {roleErrors[role.name]}
                  </li>
                ) : null,
              )}
            </ul>
          )}

          {wide ? (
            <MatrixTable data={data} granted={granted} roleChanged={roleChanged} cellChanged={cellChanged} errors={roleErrors} onToggle={toggle}
              canChange={canChangeRoles}
              onRename={(role, event) => openDialog({ kind: 'rename', role }, event)}
              onDelete={(role, event) => openDialog({ kind: 'delete', role }, event)}
            />
          ) : (
            <RoleCards data={data} granted={granted} roleChanged={roleChanged} cellChanged={cellChanged} errors={roleErrors} onToggle={toggle}
              canChange={canChangeRoles}
              onRename={(role, event) => openDialog({ kind: 'rename', role }, event)}
              onDelete={(role, event) => openDialog({ kind: 'delete', role }, event)}
            />
          )}
        </form>
      )}

      {dialog?.kind === 'add' && (
        <RoleNameModal
          title="Add a role"
          submitLabel="Add role"
          initialName=""
          returnFocusTo={opener}
          onClose={() => setDialog(null)}
          save={rolesApi.createRole}
          onSaved={(updated) => onRolesChanged(updated, 'Role added.')}
        />
      )}
      {dialog?.kind === 'rename' && (
        <RoleNameModal
          key={dialog.role.name}
          title={`Rename ${dialog.role.name}`}
          submitLabel="Rename role"
          initialName={dialog.role.name}
          notice={`Everyone with this role (${plural(dialog.role.userCount, 'account', 'accounts')}) will be signed out once.`}
          returnFocusTo={opener}
          onClose={() => setDialog(null)}
          save={(name) => rolesApi.renameRole(dialog.role.name, name)}
          onSaved={(updated) => onRolesChanged(updated, 'Role renamed.')}
        />
      )}
      {dialog?.kind === 'delete' && (
        <DeleteRoleModal
          key={dialog.role.name}
          role={dialog.role}
          returnFocusTo={opener}
          onClose={() => setDialog(null)}
          onDeleted={(updated) => onRolesChanged(updated, 'Role deleted.')}
        />
      )}
    </div>
  )
}

interface LayoutProps {
  data: RolesMatrix
  granted: (role: RoleAccess) => PermissionKey[]
  roleChanged: (role: RoleAccess) => boolean
  cellChanged: (role: RoleAccess, key: PermissionKey) => boolean
  errors: Record<string, string>
  onToggle: (role: RoleAccess, permissions: PermissionInfo[], key: PermissionKey, checked: boolean) => void
  /** Add, rename and delete are enabled only when nothing is unsaved. */
  canChange: boolean
  onRename: (role: RoleAccess, event: MouseEvent<HTMLElement>) => void
  onDelete: (role: RoleAccess, event: MouseEvent<HTMLElement>) => void
}

/** System Config and Roles can only ever be ticked for the (locked) SuperAdmin role: for every other role the box is off and cannot be changed. */
const isReserved = (role: RoleAccess, permission: PermissionInfo) => permission.superAdminOnly && !role.locked

/** The a11y attributes a role's checkboxes share when that role has a save error. */
const invalidProps = (errors: Record<string, string>, role: RoleAccess, index: number) =>
  errors[role.name] ? { 'aria-invalid': true, 'aria-describedby': errorId(index) } : {}

/** Rename and Delete for a custom role; built-in roles have neither. */
function RoleActions({ role, canChange, onRename, onDelete }: Pick<LayoutProps, 'canChange' | 'onRename' | 'onDelete'> & { role: RoleAccess }) {
  if (role.builtIn) return null
  // While disabled the unsaved-changes hint says why.
  const describedBy = canChange ? undefined : ACTIONS_HINT_ID
  return (
    <span className="roles-role-actions">
      <button
        type="button"
        className="btn"
        aria-label={`Rename ${role.name}`}
        aria-describedby={describedBy}
        disabled={!canChange}
        onClick={(event) => onRename(role, event)}
      >
        Rename
      </button>
      <button
        type="button"
        className="btn"
        aria-label={`Delete ${role.name}`}
        aria-describedby={describedBy}
        disabled={!canChange}
        onClick={(event) => onDelete(role, event)}
      >
        Delete
      </button>
    </span>
  )
}

/** Wide screens: one row per role, one column per module (the module set is fixed, so the table only ever grows downwards). */
function MatrixTable({ data, granted, roleChanged, cellChanged, errors, onToggle, canChange, onRename, onDelete }: LayoutProps) {
  return (
    <div className="roles-scroll">
      <table className="roles-table" aria-label="Role access matrix">
        <thead>
          <tr>
            <th scope="col" className="roles-table__role">Role</th>
            {data.permissions.map((permission) => (
              <th key={permission.key} scope="col">
                <span className="roles-module-label">{permission.label}</span>
                <span className="roles-module-desc">{permission.description}</span>
                {permission.superAdminOnly && <span className="roles-reserved">SuperAdmin only</span>}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {data.roles.map((role, index) => (
            <tr key={role.name}>
              <th scope="row" className="roles-table__role">
                <span className="roles-role-name">{role.name}</span>
                {role.locked && <span className="roles-badge roles-badge--locked">Locked</span>}
                {role.builtIn && <span className="roles-badge roles-badge--builtin">Built-in</span>}
                {roleChanged(role) && <span className="roles-badge roles-badge--modified">Modified</span>}
                <span className="roles-role-count">{usersLabel(role.userCount)}</span>
                <RoleActions role={role} canChange={canChange} onRename={onRename} onDelete={onDelete} />
              </th>
              {data.permissions.map((permission) => {
                const changed = cellChanged(role, permission.key)
                const reserved = isReserved(role, permission)
                return (
                  <td key={permission.key} className={changed ? 'roles-cell roles-cell--changed' : 'roles-cell'}>
                    <label className="roles-target" title={reserved ? 'SuperAdmin only' : undefined}>
                      <input
                        type="checkbox"
                        aria-label={`${role.name} can access ${permission.label}`}
                        checked={role.locked || (!reserved && granted(role).includes(permission.key))}
                        disabled={role.locked || reserved}
                        title={reserved ? 'SuperAdmin only' : undefined}
                        onChange={(event) => onToggle(role, data.permissions, permission.key, event.target.checked)}
                        {...invalidProps(errors, role, index)}
                      />
                    </label>
                    {changed && <span className="roles-changed">Changed</span>}
                  </td>
                )
              })}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

/** Narrow screens: one card per role with its modules as a checkbox list. */
function RoleCards({ data, granted, roleChanged, cellChanged, errors, onToggle, canChange, onRename, onDelete }: LayoutProps) {
  return (
    <div className="roles-cards">
      {data.roles.map((role, index) => (
        <fieldset key={role.name} className={roleChanged(role) ? 'card roles-card roles-card--modified' : 'card roles-card'}>
          <legend>
            <span className="roles-role-name">{role.name}</span>{' '}
            <span className="roles-role-count">{usersLabel(role.userCount)}</span>
            {role.locked && <span className="roles-badge roles-badge--locked">Locked</span>}
            {role.builtIn && <span className="roles-badge roles-badge--builtin">Built-in</span>}
            {roleChanged(role) && <span className="roles-badge roles-badge--modified">Modified</span>}
            <RoleActions role={role} canChange={canChange} onRename={onRename} onDelete={onDelete} />
          </legend>
          {role.locked && <p className="muted">Always has full access.</p>}
          <ul className="roles-card__list">
            {data.permissions.map((permission) => {
              const id = `${roleDomId(index)}-${permission.key}`
              const changed = cellChanged(role, permission.key)
              const reserved = isReserved(role, permission)
              return (
                <li key={permission.key} className={changed ? 'roles-check roles-check--changed' : 'roles-check'}>
                  <input
                    id={id}
                    type="checkbox"
                    checked={role.locked || (!reserved && granted(role).includes(permission.key))}
                    disabled={role.locked || reserved}
                    onChange={(event) => onToggle(role, data.permissions, permission.key, event.target.checked)}
                    {...(errors[role.name]
                      ? { 'aria-invalid': true, 'aria-describedby': `${id}-desc ${errorId(index)}` }
                      : { 'aria-describedby': `${id}-desc` })}
                  />
                  <div className="roles-check__text">
                    <label htmlFor={id}>{permission.label}</label>
                    <span id={`${id}-desc`} className="roles-module-desc">
                      {permission.description}
                    </span>
                    {reserved && <span className="roles-reserved">SuperAdmin only</span>}
                    {changed && <span className="roles-changed">Changed</span>}
                  </div>
                </li>
              )
            })}
          </ul>
        </fieldset>
      ))}
    </div>
  )
}
