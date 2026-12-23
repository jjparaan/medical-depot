import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import type { RefObject } from 'react'
import { salesApi } from './api'
import type { Sale } from './types'
import { ApiError } from '@/shared/api/client'
import { Field, firstError } from '@/shared/components/Field'
import { Modal } from '@/shared/components/Modal'
import { splitErrors } from '@/shared/lib/formErrors'
import { notify } from '@/shared/lib/notify'

const TITLE_ID = 'void-sale-title'
const FALLBACK_MESSAGE = 'Could not void the sale. Please try again.'

interface VoidSaleModalProps {
  sale: Sale
  onClose: () => void
  /** Called when the sale has been voided, before the dialog closes. */
  onVoided?: () => void
  returnFocusTo?: RefObject<HTMLElement | null>
}

/** Asks for a reason, then voids the sale (the server puts the stock back). */
export function VoidSaleModal({ sale, onClose, onVoided, returnFocusTo }: VoidSaleModalProps) {
  const queryClient = useQueryClient()
  const [reason, setReason] = useState('')
  const [fieldErrors, setFieldErrors] = useState<Record<string, string[]>>({})
  const [formMessage, setFormMessage] = useState<string | null>(null)

  const voidSale = useMutation({
    // Offline it fails at once. By default it would wait, unseen, and go out later.
    networkMode: 'always',
    mutationFn: () => salesApi.void(sale.id, reason.trim()),
    onSuccess: async () => {
      notify.success('Sale voided. The stock is back.')
      await queryClient.invalidateQueries({ queryKey: ['admin'] })
      onVoided?.()
      onClose()
    },
    onError: (error) => {
      // A 409 (already voided) carries its sentence as the error message.
      if (error instanceof ApiError && error.status === 409) {
        // The sale changed under us: refresh anything cached so a stale Void sale button goes away.
        void queryClient.invalidateQueries({ queryKey: ['admin'] })
        setFieldErrors({})
        setFormMessage(error.message || FALLBACK_MESSAGE)
        return
      }
      const split = splitErrors(error, ['reason'], FALLBACK_MESSAGE)
      setFieldErrors(split.fieldErrors)
      setFormMessage(split.formMessage)
    },
  })

  return (
    <Modal labelledBy={TITLE_ID} onClose={onClose} returnFocusTo={returnFocusTo}>
      <h2 id={TITLE_ID}>Void sale</h2>
      <form
        className="stack"
        noValidate
        onSubmit={(event) => {
          event.preventDefault()
          setFieldErrors({})
          setFormMessage(null)
          voidSale.mutate()
        }}
      >
        <Field id="void-reason" label="Reason" error={firstError(fieldErrors, 'reason')}>
          <textarea
            id="void-reason"
            maxLength={500}
            value={reason}
            onChange={(event) => {
              setReason(event.target.value)
              setFieldErrors({})
              setFormMessage(null)
            }}
          />
        </Field>
        {formMessage && (
          <div role="alert" className="alert alert--error">
            {formMessage}
          </div>
        )}
        <div className="row row--actions">
          <button type="button" className="btn" onClick={onClose} disabled={voidSale.isPending}>
            Cancel
          </button>
          <button type="submit" className="btn btn-primary" disabled={reason.trim() === '' || voidSale.isPending}>
            Void sale
          </button>
        </div>
      </form>
    </Modal>
  )
}
