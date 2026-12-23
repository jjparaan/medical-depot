import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import type { FormEvent, RefObject } from 'react'
import { purchasingApi } from './api'
import type { Order } from './types'
import { ApiError } from '@/shared/api/client'
import { DatePicker } from '@/shared/components/DatePicker'
import { Field, firstError } from '@/shared/components/Field'
import { Modal } from '@/shared/components/Modal'
import { splitErrors } from '@/shared/lib/formErrors'
import type { SplitErrors } from '@/shared/lib/formErrors'
import { todayInManila } from '@/shared/lib/format'
import { notify } from '@/shared/lib/notify'

const noErrors: SplitErrors = { fieldErrors: {}, formMessage: null }

interface EditDetailsModalProps {
  order: Order
  returnFocusTo: RefObject<HTMLElement | null>
  onClose: () => void
  onSaved: (order: Order) => void
}

/** The expected date and notes: all that can still change once an order is placed. */
export function EditDetailsModal({ order, returnFocusTo, onClose, onSaved }: EditDetailsModalProps) {
  const queryClient = useQueryClient()
  const [expectedOn, setExpectedOn] = useState(order.expectedOn ?? '')
  const [notes, setNotes] = useState(order.notes ?? '')
  const [errors, setErrors] = useState<SplitErrors>(noErrors)
  const dateButton = useRef<HTMLButtonElement>(null)

  function clearDate() {
    setExpectedOn('')
    // The clear button goes with the date.
    dateButton.current?.focus()
  }

  const save = useMutation({
    // The server keeps the supplier and lines of a placed order; the request still has to carry them.
    mutationFn: () =>
      purchasingApi.updateOrder(order.id, {
        supplierId: order.supplierId,
        expectedOn: expectedOn || null,
        notes: notes.trim() || null,
        lines: order.lines.map(({ productId, quantity, unitCost }) => ({ productId, quantity, unitCost })),
      }),
    onSuccess: (saved) => {
      notify.success('Order saved.')
      onSaved(saved)
    },
    onError: (error) => {
      if (error instanceof ApiError && error.status === 409) {
        setErrors({ fieldErrors: {}, formMessage: error.message })
        void queryClient.invalidateQueries({ queryKey: ['admin'] })
        return
      }
      setErrors(splitErrors(error, ['expectedOn', 'notes'], 'Could not save the order.'))
    },
  })

  function onSubmit(event: FormEvent) {
    event.preventDefault()
    setErrors(noErrors)
    save.mutate()
  }

  const error = (key: string) => firstError(errors.fieldErrors, key)

  return (
    <Modal labelledBy="details-heading" returnFocusTo={returnFocusTo} onClose={() => !save.isPending && onClose()}>
      <form className="stack" onSubmit={onSubmit} noValidate>
        <h2 id="details-heading">Edit details</h2>
        {errors.formMessage && (
          <div role="alert" className="alert alert--error">
            {errors.formMessage}
          </div>
        )}
        <div className="field">
          <label id="details-expected-label" htmlFor="details-expected">
            Expected date
          </label>
          <DatePicker
            id="details-expected"
            labelId="details-expected-label"
            value={expectedOn}
            onChange={setExpectedOn}
            today={todayInManila()}
            buttonRef={dateButton}
          />
          {expectedOn && (
            <button type="button" className="btn" onClick={clearDate}>
              Clear expected date
            </button>
          )}
          {error('expectedOn') && <span className="field-error">{error('expectedOn')}</span>}
        </div>
        <Field id="details-notes" label="Notes" error={error('notes')}>
          <textarea id="details-notes" value={notes} onChange={(event) => setNotes(event.target.value)} />
        </Field>
        <div className="row row--actions">
          <button type="button" className="btn" onClick={onClose} disabled={save.isPending}>
            Cancel
          </button>
          <button type="submit" className="btn btn-primary" disabled={save.isPending}>
            Save
          </button>
        </div>
      </form>
    </Modal>
  )
}
