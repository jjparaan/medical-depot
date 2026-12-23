import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useEffect, useRef, useState } from 'react'
import { adminInquiriesApi } from './api'
import type { Inquiry } from './types'
import { ApiError } from '@/shared/api/client'
import { DatePicker } from '@/shared/components/DatePicker'
import { splitErrors } from '@/shared/lib/formErrors'
import { daysFromTodayInManila, followUpStatus, formatDateOnly, todayInManila } from '@/shared/lib/format'
import { notify } from '@/shared/lib/notify'

/** The server accepts a date up to a year ahead. */
const MAX_DAYS_AHEAD = 365
const FALLBACK_MESSAGE = 'Could not save the follow-up. Please try again.'

/** The follow-up line of an inquiry row, with an inline form to set, change or clear the date. Closed inquiries have none. */
export function FollowUpControl({ inquiry }: { inquiry: Inquiry }) {
  const queryClient = useQueryClient()
  const [editing, setEditing] = useState(false)
  const [value, setValue] = useState('')
  const [message, setMessage] = useState<string | null>(null)
  const openButton = useRef<HTMLButtonElement>(null)
  const returnFocus = useRef(false)

  const close = () => {
    returnFocus.current = true
    setEditing(false)
  }

  // The form and the Set/Change button swap places: the calendar takes focus when the form opens, the button when it closes.
  useEffect(() => {
    if (!editing && returnFocus.current) {
      returnFocus.current = false
      openButton.current?.focus()
    }
  }, [editing])

  const save = useMutation({
    mutationFn: (followUpOn: string | null) => adminInquiriesApi.setFollowUp(inquiry.id, followUpOn),
    onSuccess: async (_saved, followUpOn) => {
      notify.success(followUpOn ? 'Follow-up saved.' : 'Follow-up cleared.')
      await queryClient.invalidateQueries({ queryKey: ['admin'] })
      close()
    },
    onError: (error) => {
      // The inquiry may have changed under us (closed by someone else): refresh so the row shows the truth.
      void queryClient.invalidateQueries({ queryKey: ['admin'] })
      if (error instanceof ApiError && error.status === 409) {
        setMessage(error.message || FALLBACK_MESSAGE)
        return
      }
      // The form renders no field errors of its own, so every server message lands in the one alert.
      setMessage(splitErrors(error, [], FALLBACK_MESSAGE).formMessage)
    },
  })

  if (inquiry.status === 'Closed') return null

  const current = inquiry.followUpOn
  const status = current ? followUpStatus(current, todayInManila()) : null
  const customer = inquiry.customerName

  const open = () => {
    // An overdue date is not a valid pick (the server refuses the past), so it is left blank.
    setValue(current && current >= todayInManila() ? current : '')
    setMessage(null)
    setEditing(true)
  }
  const submit = (followUpOn: string | null) => {
    setMessage(null)
    save.mutate(followUpOn)
  }

  return (
    <div className="followup">
      <div className="row">
        <span className={current ? undefined : 'muted'}>{current ? `Follow up ${formatDateOnly(current)}` : 'No follow-up set'}</span>
        {status === 'overdue' && <span className="badge badge--bad">Overdue</span>}
        {status === 'today' && <span className="badge">Due today</span>}
        {!editing && (
          <button
            ref={openButton}
            type="button"
            className="btn"
            aria-label={`${current ? 'Change' : 'Set'} follow-up for ${customer}`}
            onClick={open}
          >
            {current ? 'Change' : 'Set follow-up'}
          </button>
        )}
      </div>
      {editing && (
        <form
          className="followup__form"
          noValidate
          onSubmit={(event) => {
            event.preventDefault()
            if (value) submit(value)
          }}
        >
          <div className="field">
            <label id={`followup-${inquiry.id}-label`} htmlFor={`followup-${inquiry.id}`}>
              Follow-up date
            </label>
            <DatePicker
              id={`followup-${inquiry.id}`}
              labelId={`followup-${inquiry.id}-label`}
              value={value}
              min={todayInManila()}
              max={daysFromTodayInManila(MAX_DAYS_AHEAD)}
              today={todayInManila()}
              defaultOpen
              onChange={(picked) => {
                setValue(picked)
                setMessage(null)
              }}
            />
          </div>
          {message && (
            <div role="alert" className="alert alert--error">
              {message}
            </div>
          )}
          <div className="row">
            <button type="submit" className="btn btn-primary" disabled={value === '' || save.isPending}>
              Save
            </button>
            {current && (
              <button type="button" className="btn" disabled={save.isPending} onClick={() => submit(null)}>
                Clear
              </button>
            )}
            <button type="button" className="btn" disabled={save.isPending} onClick={close}>
              Cancel
            </button>
          </div>
        </form>
      )}
    </div>
  )
}
