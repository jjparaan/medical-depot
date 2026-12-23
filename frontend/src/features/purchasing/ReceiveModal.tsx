import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import type { FormEvent, RefObject } from 'react'
import { flushSync } from 'react-dom'
import { purchasingApi } from './api'
import type { Order, OrderLine, ReceiptLineInput } from './types'
import { ApiError } from '@/shared/api/client'
import { Field, firstError } from '@/shared/components/Field'
import { Modal } from '@/shared/components/Modal'
import { splitErrors } from '@/shared/lib/formErrors'
import { todayInManila } from '@/shared/lib/format'
import { notify } from '@/shared/lib/notify'

const fallbackMessage = 'Could not receive the stock. Check the receiving history before trying again.'
const lineFields = ['lineId', 'quantity', 'lotNumber', 'expiryDate'] as const

type LineErrors = Partial<Record<(typeof lineFields)[number], string>>

interface Entry {
  /** Undefined until typed in: the field then shows what is outstanding. */
  quantity?: string
  lotNumber: string
  expiryDate: string
}

interface Errors {
  /** By line id, so that a message stays with its line whatever was sent or has changed since. */
  lines: Record<string, LineErrors>
  form: string | null
}

const noErrors: Errors = { lines: {}, form: null }
const emptyEntry: Entry = { lotNumber: '', expiryDate: '' }
const outstanding = (line: OrderLine) => line.quantity - line.receivedQuantity

/** The server's answer to a refused receipt, with `lines[i].…` moved onto the line that was sent at position i. */
function serverErrors(error: unknown, sent: ReceiptLineInput[]): Errors {
  if (error instanceof ApiError && error.status === 409) return { lines: {}, form: error.message }

  const keys = sent.flatMap((_, i) => lineFields.map((field) => `lines[${i}].${field}`))
  const { fieldErrors, formMessage } = splitErrors(error, ['lines', ...keys], fallbackMessage)
  const lines: Record<string, LineErrors> = {}
  sent.forEach((line, i) => {
    for (const field of lineFields) {
      const message = firstError(fieldErrors, `lines[${i}].${field}`)
      if (message) lines[line.lineId] = { ...lines[line.lineId], [field]: message }
    }
  })
  return { lines, form: firstError(fieldErrors, 'lines') ?? formMessage }
}

interface ReceiveModalProps {
  order: Order
  returnFocusTo: RefObject<HTMLElement | null>
  onClose: () => void
  onReceived: (order: Order) => void
}

/** What arrived: one row for each line still outstanding. */
export function ReceiveModal({ order, returnFocusTo, onClose, onReceived }: ReceiveModalProps) {
  const queryClient = useQueryClient()
  const [entries, setEntries] = useState<Record<string, Entry>>({})
  const [errors, setErrors] = useState<Errors>(noErrors)
  const form = useRef<HTMLFormElement>(null)
  // A receipt sent twice counts twice, and `isPending` only shows on the next render.
  const sending = useRef(false)

  const rows = order.lines.filter((line) => outstanding(line) > 0)
  const receivable = (order.status === 'Ordered' || order.status === 'PartlyReceived') && rows.length > 0

  const receive = useMutation({
    mutationFn: (lines: ReceiptLineInput[]) => purchasingApi.receive(order.id, lines),
    onSuccess: (received) => {
      notify.success('Stock received.')
      onReceived(received)
    },
    onError: (error, sent) => {
      // Rendered at once, so that the first field marked invalid can be found.
      flushSync(() => setErrors(serverErrors(error, sent)))
      focusFirstInvalid()
      // Whatever went wrong, what is shown may be out of date: received meanwhile, or expiry tracking switched.
      void queryClient.invalidateQueries({ queryKey: ['admin'] })
    },
    onSettled: () => {
      sending.current = false
    },
  })

  const focusFirstInvalid = () => form.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus()
  const entry = (line: OrderLine) => entries[line.id] ?? emptyEntry
  const quantityText = (line: OrderLine) => entry(line).quantity ?? String(outstanding(line))
  const change = (lineId: string, values: Partial<Entry>) =>
    setEntries((current) => ({ ...current, [lineId]: { ...(current[lineId] ?? emptyEntry), ...values } }))

  function onSubmit(event: FormEvent) {
    event.preventDefault()
    if (sending.current || !receivable) return

    const problems: Record<string, LineErrors> = {}
    const lines: ReceiptLineInput[] = []
    for (const line of rows) {
      const text = quantityText(line).trim()
      const quantity = Number(text)
      if (text === '' || !Number.isInteger(quantity) || quantity < 0) {
        problems[line.id] = { quantity: 'Enter a whole number, or 0 to skip this line.' }
      } else if (quantity > outstanding(line)) {
        problems[line.id] = { quantity: `At most ${outstanding(line)} still to receive.` }
      } else if (quantity > 0) {
        const { lotNumber, expiryDate } = entry(line)
        lines.push({
          lineId: line.id,
          quantity,
          ...(line.tracksExpiry ? { lotNumber: lotNumber.trim() || null, expiryDate: expiryDate || null } : {}),
        })
      }
    }
    const invalid = Object.keys(problems).length > 0
    const nothing = !invalid && lines.length === 0
    // Rendered at once, so that the first field marked invalid can be found.
    flushSync(() => setErrors({ lines: problems, form: nothing ? 'Enter a quantity for at least one line.' : null }))
    if (invalid || nothing) {
      focusFirstInvalid()
      return
    }
    sending.current = true
    receive.mutate(lines)
  }

  // A line received in full meanwhile has no row left, so its message is given with the form's.
  const orphaned = order.lines
    .filter((line) => !rows.includes(line) && errors.lines[line.id])
    .map((line) => `${line.productName}: ${Object.values(errors.lines[line.id]).join(' ')}`)
  const alerts = [errors.form, ...orphaned].filter(Boolean)
  // The order can be read again while the dialog is open, and have been finished elsewhere: say why nothing can be sent.
  if (!receivable && alerts.length === 0) alerts.push('There is nothing left to receive on this order.')

  return (
    <Modal labelledBy="receive-heading" returnFocusTo={returnFocusTo} onClose={() => !receive.isPending && onClose()}>
      <form ref={form} className="stack" onSubmit={onSubmit} noValidate>
        <h2 id="receive-heading">Receive {order.number}</h2>
        {alerts.length > 0 && (
          <div role="alert" className="alert alert--error">
            {alerts.map((message) => (
              <div key={message}>{message}</div>
            ))}
          </div>
        )}
        <p className="muted">Enter 0 for a line that did not arrive.</p>
        {rows.map((line) => {
          const error = errors.lines[line.id] ?? {}
          // Messages for fields this row does not show (expiry tracking was switched off while the dialog was open).
          const unshown = [error.lineId, ...(line.tracksExpiry ? [] : [error.lotNumber, error.expiryDate])].filter(Boolean)
          return (
            <fieldset key={line.id} className="order-line">
              <legend>
                {line.productName} ({line.sku})
              </legend>
              {unshown.map((message) => (
                <p key={message} className="field-error">
                  {message}
                </p>
              ))}
              <div className="order-line__fields">
                <Field id={`receive-quantity-${line.id}`} label="Quantity" hint={`${outstanding(line)} outstanding`} error={error.quantity}>
                  <input
                    id={`receive-quantity-${line.id}`}
                    type="number"
                    inputMode="numeric"
                    min={0}
                    max={outstanding(line)}
                    step={1}
                    value={quantityText(line)}
                    onChange={(event) => change(line.id, { quantity: event.target.value })}
                  />
                </Field>
                {line.tracksExpiry && (
                  <>
                    <Field id={`receive-lot-${line.id}`} label="Lot number" error={error.lotNumber}>
                      <input
                        id={`receive-lot-${line.id}`}
                        autoComplete="off"
                        value={entry(line).lotNumber}
                        onChange={(event) => change(line.id, { lotNumber: event.target.value })}
                      />
                    </Field>
                    <Field id={`receive-expiry-${line.id}`} label="Expiry date" error={error.expiryDate}>
                      <input
                        id={`receive-expiry-${line.id}`}
                        type="date"
                        min={todayInManila()}
                        value={entry(line).expiryDate}
                        onChange={(event) => change(line.id, { expiryDate: event.target.value })}
                      />
                    </Field>
                  </>
                )}
              </div>
            </fieldset>
          )
        })}
        <div className="row row--actions">
          <button type="button" className="btn" onClick={onClose} disabled={receive.isPending}>
            Cancel
          </button>
          <button type="submit" className="btn btn-primary" disabled={receive.isPending || !receivable}>
            Receive
          </button>
        </div>
      </form>
    </Modal>
  )
}
