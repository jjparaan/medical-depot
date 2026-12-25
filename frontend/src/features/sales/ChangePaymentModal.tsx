import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import type { RefObject } from 'react'
import { flushSync } from 'react-dom'
import { salesApi } from './api'
import { checkPayment, paymentClaim, paymentErrorKeys } from './payment'
import type { PaymentForm } from './payment'
import { PaymentFields } from './PaymentFields'
import type { Sale } from './types'
import { ApiError } from '@/shared/api/client'
import { Modal } from '@/shared/components/Modal'
import { splitErrors } from '@/shared/lib/formErrors'
import { notify } from '@/shared/lib/notify'

const TITLE_ID = 'change-payment-title'
const FALLBACK_MESSAGE = 'Could not change the payment. Please try again.'

interface ChangePaymentModalProps {
  sale: Sale
  onClose: () => void
  returnFocusTo?: RefObject<HTMLElement | null>
}

/** Corrects how a sale was paid. */
export function ChangePaymentModal({ sale, onClose, returnFocusTo }: ChangePaymentModalProps) {
  const queryClient = useQueryClient()
  const [payment, setPayment] = useState<PaymentForm>({
    method: sale.paymentMethod ?? '',
    reference: sale.paymentReference ?? '',
    received: '',
  })
  const [fieldErrors, setFieldErrors] = useState<Record<string, string[]>>({})
  const [formMessage, setFormMessage] = useState<string | null>(null)
  const form = useRef<HTMLFormElement>(null)

  /** Rendered at once, so that the first field marked invalid can be found. */
  function showErrors(errors: Record<string, string[]>, message: string | null = null) {
    flushSync(() => {
      setFieldErrors(errors)
      setFormMessage(message)
    })
    form.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus()
  }

  const change = useMutation({
    mutationFn: () => salesApi.changePayment(sale.id, paymentClaim(payment)),
    onSuccess: async () => {
      notify.success('Payment changed.')
      await queryClient.invalidateQueries({ queryKey: ['admin'] })
      onClose()
    },
    onError: (error) => {
      // A 409 (the sale is voided) carries its sentence as the error message.
      if (error instanceof ApiError && error.status === 409) {
        // The sale changed under us: refresh anything cached so a stale Change payment button goes away.
        void queryClient.invalidateQueries({ queryKey: ['admin'] })
        setFieldErrors({})
        setFormMessage(error.message || FALLBACK_MESSAGE)
        return
      }
      const split = splitErrors(error, paymentErrorKeys, FALLBACK_MESSAGE)
      showErrors(split.fieldErrors, split.formMessage)
    },
  })

  return (
    <Modal labelledBy={TITLE_ID} onClose={onClose} returnFocusTo={returnFocusTo}>
      <h2 id={TITLE_ID}>Change payment</h2>
      <form
        ref={form}
        className="stack"
        noValidate
        onSubmit={(event) => {
          event.preventDefault()
          if (change.isPending) return
          const problems = checkPayment(payment)
          showErrors(problems)
          if (Object.keys(problems).length === 0) change.mutate()
        }}
      >
        <PaymentFields
          idPrefix="change"
          form={payment}
          errors={fieldErrors}
          readOnly={change.isPending}
          onChange={(patch, key) => {
            setPayment((current) => ({ ...current, ...patch }))
            if (key) setFieldErrors((current) => ({ ...current, [key]: [] }))
            setFormMessage(null)
          }}
        />
        {formMessage && (
          <div role="alert" className="alert alert--error">
            {formMessage}
          </div>
        )}
        <div className="row row--actions">
          <button type="button" className="btn" onClick={onClose} disabled={change.isPending}>
            Cancel
          </button>
          <button type="submit" className="btn btn-primary" disabled={change.isPending}>
            Save payment
          </button>
        </div>
      </form>
    </Modal>
  )
}
