import { useMutation } from '@tanstack/react-query'
import { useState } from 'react'
import type { FormEvent, RefObject } from 'react'
import type { RolesMatrix } from './types'
import { ApiError } from '@/shared/api/client'
import { Field, firstError } from '@/shared/components/Field'
import { Modal } from '@/shared/components/Modal'

interface RoleNameModalProps {
  /** The dialog's heading and accessible name, e.g. "Add a role". */
  title: string
  submitLabel: string
  initialName: string
  /** A warning above the field, e.g. that renaming signs people out. */
  notice?: string
  returnFocusTo: RefObject<HTMLElement | null>
  onClose: () => void
  /** The request: create or rename. It answers the new matrix. */
  save: (name: string) => Promise<RolesMatrix>
  onSaved: (matrix: RolesMatrix) => void
}

const fallbackMessage = 'Could not save the role. Please try again.'

/** One field dialog shared by "Add a role" and "Rename": a name, validated by the server. */
export function RoleNameModal({ title, submitLabel, initialName, notice, returnFocusTo, onClose, save, onSaved }: RoleNameModalProps) {
  const [name, setName] = useState(initialName)
  const [errors, setErrors] = useState<Record<string, string[]>>({})
  const [formError, setFormError] = useState<string | null>(null)

  const mutation = useMutation({
    mutationFn: (value: string) => save(value),
    onSuccess: onSaved,
    onError: (error) => {
      if (error instanceof ApiError && error.status === 400 && firstError(error.errors, 'name')) {
        setErrors(error.errors)
        setFormError(null)
        return
      }
      setErrors({})
      setFormError(error instanceof ApiError && error.message ? error.message : fallbackMessage)
    },
  })

  function onSubmit(event: FormEvent) {
    event.preventDefault()
    setErrors({})
    setFormError(null)
    mutation.mutate(name.trim())
  }

  return (
    <Modal labelledBy="role-name-heading" returnFocusTo={returnFocusTo} onClose={() => !mutation.isPending && onClose()}>
      <form className="stack" onSubmit={onSubmit} noValidate>
        <h2 id="role-name-heading">{title}</h2>
        {notice && <p className="muted">{notice}</p>}
        {formError && (
          <div role="alert" className="alert alert--error">
            {formError}
          </div>
        )}
        <Field
          id="roleName"
          label="Role name"
          hint="2 to 40 characters: letters, digits, spaces and hyphens."
          error={firstError(errors, 'name')}
        >
          <input id="roleName" autoComplete="off" spellCheck={false} value={name} onChange={(event) => setName(event.target.value)} />
        </Field>
        <div className="row row--actions">
          <button type="button" className="btn" onClick={onClose} disabled={mutation.isPending}>
            Cancel
          </button>
          <button type="submit" className="btn btn-primary" disabled={mutation.isPending}>
            {submitLabel}
          </button>
        </div>
      </form>
    </Modal>
  )
}
