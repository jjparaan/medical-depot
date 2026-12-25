import { useMutation } from '@tanstack/react-query'
import { useState } from 'react'
import type { FormEvent, RefObject } from 'react'
import { purchasingApi } from './api'
import type { Supplier, SupplierInput } from './types'
import { ToggleField, Field, firstError } from '@/shared/components/Field'
import { Modal } from '@/shared/components/Modal'
import { splitErrors } from '@/shared/lib/formErrors'
import type { SplitErrors } from '@/shared/lib/formErrors'

const fieldKeys = ['name', 'contactPerson', 'phone', 'email', 'notes']
const noErrors: SplitErrors = { fieldErrors: {}, formMessage: null }

interface SupplierModalProps {
  /** The supplier to edit; none to add one. */
  supplier?: Supplier
  returnFocusTo: RefObject<HTMLElement | null>
  onClose: () => void
  onSaved: () => void
}

export function SupplierModal({ supplier, returnFocusTo, onClose, onSaved }: SupplierModalProps) {
  const [form, setForm] = useState({
    name: supplier?.name ?? '',
    contactPerson: supplier?.contactPerson ?? '',
    phone: supplier?.phone ?? '',
    email: supplier?.email ?? '',
    notes: supplier?.notes ?? '',
  })
  const [isActive, setIsActive] = useState(supplier?.isActive ?? true)
  const [errors, setErrors] = useState<SplitErrors>(noErrors)

  const save = useMutation({
    mutationFn: (input: SupplierInput) =>
      supplier ? purchasingApi.updateSupplier(supplier.id, input) : purchasingApi.createSupplier(input),
    onSuccess: onSaved,
    onError: (error) => setErrors(splitErrors(error, fieldKeys, 'Could not save the supplier.')),
  })

  function onSubmit(event: FormEvent) {
    event.preventDefault()
    setErrors(noErrors)
    const blank = (value: string) => value.trim() || null
    save.mutate({
      name: form.name.trim(),
      contactPerson: blank(form.contactPerson),
      phone: blank(form.phone),
      email: blank(form.email),
      notes: blank(form.notes),
      isActive,
    })
  }

  const bind = (key: keyof typeof form) => ({
    value: form[key],
    onChange: (event: { target: { value: string } }) => setForm((current) => ({ ...current, [key]: event.target.value })),
  })
  const error = (key: string) => firstError(errors.fieldErrors, key)

  return (
    <Modal labelledBy="supplier-heading" returnFocusTo={returnFocusTo} onClose={() => !save.isPending && onClose()}>
      <form className="stack" onSubmit={onSubmit} noValidate>
        <h2 id="supplier-heading">{supplier ? 'Edit supplier' : 'Add a supplier'}</h2>
        {errors.formMessage && (
          <div role="alert" className="alert alert--error">
            {errors.formMessage}
          </div>
        )}
        <Field id="supplier-name" label="Name" error={error('name')}>
          <input id="supplier-name" autoComplete="off" {...bind('name')} />
        </Field>
        <Field id="supplier-contact" label="Contact person" error={error('contactPerson')}>
          <input id="supplier-contact" autoComplete="off" {...bind('contactPerson')} />
        </Field>
        <Field id="supplier-phone" label="Phone" error={error('phone')}>
          <input id="supplier-phone" type="tel" autoComplete="off" {...bind('phone')} />
        </Field>
        <Field id="supplier-email" label="Email" error={error('email')}>
          <input id="supplier-email" type="email" autoComplete="off" {...bind('email')} />
        </Field>
        <Field id="supplier-notes" label="Notes" error={error('notes')}>
          <textarea id="supplier-notes" {...bind('notes')} />
        </Field>
        {supplier && <ToggleField id="supplier-active" label="Active" checked={isActive} onChange={setIsActive} />}
        <div className="row row--actions">
          <button type="button" className="btn" onClick={onClose} disabled={save.isPending}>
            Cancel
          </button>
          <button type="submit" className="btn btn-primary" disabled={save.isPending}>
            {supplier ? 'Save' : 'Add supplier'}
          </button>
        </div>
      </form>
    </Modal>
  )
}
