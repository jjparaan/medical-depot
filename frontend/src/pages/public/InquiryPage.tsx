import { useMutation } from '@tanstack/react-query'
import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { ApiError } from '@/shared/api/client'
import { inquiryApi } from '../../api/inquiries'
import type { InquiryCreated } from '../../api/types'
import { Field, firstError } from '@/shared/components/Field'
import { useInquiryCart } from '../../inquiry/InquiryCartContext'
import { splitErrors } from '@/shared/lib/formErrors'
import { formatMoney } from '@/shared/lib/format'

/** Keys rendered next to a field; any other 400 key (items, request, ...) becomes a form-level alert. */
const fieldKeys = ['customerName', 'phone', 'email', 'message']
const fallbackMessage = 'We could not send your inquiry. Please check your details and try again.'

export function InquiryPage() {
  const cart = useInquiryCart()
  const [form, setForm] = useState({ customerName: '', phone: '', email: '', message: '' })
  const [errors, setErrors] = useState<Record<string, string[]>>({})
  const [formError, setFormError] = useState<string | null>(null)
  const [sent, setSent] = useState<{ result: InquiryCreated; phone: string } | null>(null)

  const submit = useMutation({
    mutationFn: inquiryApi.create,
    onSuccess: (result, input) => {
      setSent({ result, phone: input.phone })
      cart.clear()
    },
    onError: (error) => {
      if (error instanceof ApiError && error.status === 429) {
        setFormError('Too many requests. Please wait a minute and try again.')
        return
      }
      const { fieldErrors, formMessage } = splitErrors(error, fieldKeys, fallbackMessage)
      setErrors(fieldErrors)
      setFormError(formMessage)
    },
  })

  if (sent) {
    return (
      <div className="stack">
        <h1>Inquiry sent</h1>
        <p>Thank you. Our staff will contact you on {sent.phone} to confirm availability.</p>
        {sent.result.requiresPrescription && (
          <div className="alert alert--info">
            Some items need a prescription. Please bring a valid prescription when you collect them.
          </div>
        )}
        <Link to="/" className="btn btn-primary">
          Continue browsing
        </Link>
      </div>
    )
  }

  if (cart.lines.length === 0) {
    return (
      <div className="stack">
        <h1>Your inquiry list</h1>
        <p>Your inquiry list is empty.</p>
        <Link to="/" className="btn btn-primary">
          Browse products
        </Link>
      </div>
    )
  }

  const estimatedTotal = cart.lines.reduce((total, l) => total + l.price * l.quantity, 0)

  function onSubmit(event: FormEvent) {
    event.preventDefault()
    const local: Record<string, string[]> = {}
    if (!form.customerName.trim()) local.customerName = ['Please enter your name.']
    if (!form.phone.trim()) local.phone = ['Please enter a phone number we can reach you on.']
    setErrors(local)
    setFormError(null)
    if (Object.keys(local).length > 0) return

    submit.mutate({
      customerName: form.customerName.trim(),
      phone: form.phone.trim(),
      email: form.email.trim() || null,
      message: form.message.trim() || null,
      items: cart.lines.map((l) => ({ productId: l.productId, quantity: l.quantity })),
    })
  }

  const set = (key: keyof typeof form) => (event: { target: { value: string } }) =>
    setForm((current) => ({ ...current, [key]: event.target.value }))

  return (
    <div className="stack">
      <h1>Your inquiry list</h1>
      <p className="muted">
        This is not an order. Tell us what you need and our staff will confirm availability and the final price.
      </p>

      <ul className="stack" aria-label="Items">
        {cart.lines.map((l) => (
          <li key={l.productId} className="card stack">
            <div className="row row--between">
              <Link to={`/products/${l.slug}`} className="tap-link">
                {l.name}
              </Link>
              <span className="price">{formatMoney(l.price * l.quantity)}</span>
            </div>
            {l.isPrescriptionOnly && <span className="badge badge--rx">Prescription required</span>}
            <div className="row row--between">
              <div className="row">
                <button
                  type="button"
                  className="btn"
                  disabled={l.quantity <= 1}
                  aria-label={`Decrease quantity of ${l.name}`}
                  onClick={() => cart.setQuantity(l.productId, l.quantity - 1)}
                >
                  −
                </button>
                <span aria-live="polite">{l.quantity}</span>
                <button
                  type="button"
                  className="btn"
                  disabled={l.quantity >= 999}
                  aria-label={`Increase quantity of ${l.name}`}
                  onClick={() => cart.setQuantity(l.productId, l.quantity + 1)}
                >
                  +
                </button>
              </div>
              <button type="button" className="btn btn-danger" onClick={() => cart.remove(l.productId)}>
                Remove {l.name}
              </button>
            </div>
          </li>
        ))}
      </ul>

      <section aria-label="Estimated total" className="card row row--between">
        <span>Estimated total</span>
        <span className="price">{formatMoney(estimatedTotal)}</span>
      </section>

      <form className="stack" onSubmit={onSubmit} noValidate>
        <h2>Your contact details</h2>
        {formError && (
          <div role="alert" className="alert alert--error">
            {formError}
          </div>
        )}
        <div className="form-grid form-grid--2">
          <Field id="customerName" label="Your name" error={firstError(errors, 'customerName')}>
            <input id="customerName" autoComplete="name" value={form.customerName} onChange={set('customerName')} />
          </Field>
          <Field id="phone" label="Phone number" error={firstError(errors, 'phone')}>
            <input id="phone" type="tel" autoComplete="tel" value={form.phone} onChange={set('phone')} />
          </Field>
        </div>
        <Field id="email" label="Email (optional)" error={firstError(errors, 'email')}>
          <input id="email" type="email" autoComplete="email" value={form.email} onChange={set('email')} />
        </Field>
        <Field id="message" label="Message (optional)" error={firstError(errors, 'message')}>
          <textarea id="message" value={form.message} onChange={set('message')} />
        </Field>
        <button type="submit" className="btn btn-primary btn-block" disabled={submit.isPending}>
          Send inquiry
        </button>
      </form>
    </div>
  )
}
