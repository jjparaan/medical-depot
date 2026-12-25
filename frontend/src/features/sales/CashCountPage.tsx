import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { flushSync } from 'react-dom'
import { salesApi } from './api'
import { emptyCashCountFields, savedCashCountFields } from './cashCount'
import type { CashCountFields } from './cashCount'
import { CashCountForm } from './CashCountForm'
import { CashCountHistory } from './CashCountHistory'
import { CashCountResult } from './CashCountResult'
import type { CashCount, TodaysCashCount } from './types'
import { useAuth } from '@/features/auth'
import { formatExpiryDate } from '@/shared/lib/format'
import { newId } from '@/shared/lib/newId'
import { notify } from '@/shared/lib/notify'
import { Loading } from '@/shared/components/Loading'
import { useReveal } from '@/shared/lib/useSlow'

/** Under 'admin', so that recording or voiding a sale makes it out of date. */
const TODAY_KEY = ['admin', 'sales', 'cash-count', 'today']

/** What the open form counts and started from. */
interface FormState {
  /** New for each opening, so that new starting values mean a new form; a change of day keeps it. */
  id: string
  date: string
  replaces: number | null
  initial: CashCountFields
}

/** The form for a day not yet counted. */
const firstCount = (today: TodaysCashCount): FormState => ({
  id: newId(),
  date: today.date,
  replaces: null,
  initial: emptyCashCountFields(today.defaultStartingCash),
})

/** The end-of-day count of the cash drawer: today's form or result, and the earlier counts. */
export function CashCountPage() {
  const { can } = useAuth()
  const queryClient = useQueryClient()
  const todays = useQuery({
    queryKey: TODAY_KEY,
    queryFn: salesApi.todaysCashCount,
    // Always read on arrival. Not on coming back to the window: a count saved elsewhere must not take the form away.
    refetchOnMount: 'always',
    refetchOnReconnect: false,
  })
  // Undefined until today's count has been read, then null while the result is shown.
  const [form, setForm] = useState<FormState | null | undefined>(undefined)
  const [message, setMessage] = useState<string | null>(null)
  // The day whose result is shown, so that a later day's read brings the form back.
  const [resultDate, setResultDate] = useState('')
  // Set when a result should take the focus as soon as it is on screen.
  const focusResult = useRef(false)
  const again = useRef<HTMLButtonElement>(null)
  const data = todays.data

  // Chosen once, from a fresh read: later reads do not swap a form someone is typing in for a result.
  const undecided = form === undefined || (form === null && !data?.count && data !== undefined && data.date > resultDate)
  if (undecided && data && todays.isFetchedAfterMount && !todays.isError) {
    setForm(data.count ? null : firstCount(data))
    setResultDate(data.date)
  }

  const takeFocus = (element: HTMLElement | null) => {
    if (!element || !focusResult.current) return
    focusResult.current = false
    element.focus()
  }

  function countAgain(count: CashCount) {
    flushSync(() => {
      setForm({ id: newId(), date: count.date, replaces: count.attempt, initial: savedCashCountFields(count) })
      setMessage(null)
    })
    document.getElementById('cash-bills1000')?.focus()
  }

  function cancel() {
    flushSync(() => {
      setForm(null)
      setMessage(null)
    })
    again.current?.focus()
  }

  function saved(count: CashCount) {
    queryClient.setQueryData<TodaysCashCount>(TODAY_KEY, (current) => current && { ...current, date: count.date, count })
    focusResult.current = true
    setResultDate(count.date)
    setForm(null)
    setMessage(null)
    notify.success('Cash count saved.')
    void queryClient.invalidateQueries({ queryKey: ['admin'] })
  }

  async function conflict(sentence: string) {
    const { data: fresh, isError } = await todays.refetch()
    void queryClient.invalidateQueries({ queryKey: ['admin', 'sales', 'cash-count', 'list'] })
    setMessage(sentence)
    if (isError || !fresh) return
    // Someone else's count is shown. On a new day with none, a first count keeps what was typed; a recount starts over,
    // because its values were the saved count of the day before.
    if (fresh.count) {
      focusResult.current = true
      setResultDate(fresh.date)
      setForm(null)
    } else if (form && form.replaces !== null && form.date !== fresh.date) {
      // A new form takes the old one's place, and the focus that was in it has to go somewhere.
      flushSync(() => setForm(firstCount(fresh)))
      document.getElementById('cash-bills1000')?.focus()
    } else setForm((current) => current && { ...current, date: fresh.date, replaces: null })
  }

  const count = data?.count
  const reveal = useReveal(form === undefined && !todays.isError)

  return (
    <div className="stack">
      <div>
        <h1>Cash count</h1>
        {data && <p className="muted">{formatExpiryDate(form?.date ?? data.date)}</p>}
      </div>

      {form === undefined && !todays.isError && <Loading label="Loading…" shape="form" />}
      {form === undefined && todays.isError && (
        <div role="alert" className="alert alert--error row row--between">
          <span>Could not load the cash count.</span>
          <button type="button" className="btn" onClick={() => void todays.refetch()}>
            Retry
          </button>
        </div>
      )}
      {form === null && count && message && (
        <div role="alert" className="alert alert--error">
          {message}
        </div>
      )}
      {/* One wrapper for the form and the result, so that going from one to the other does not fade again. */}
      {form !== undefined && (
        <div className={reveal ? 'stack reveal' : 'stack'}>
          {form && (
            <CashCountForm
              key={form.id}
              date={form.date}
              replaces={form.replaces}
              initial={form.initial}
              message={message}
              onSaved={saved}
              onConflict={conflict}
              onCancel={form.replaces === null ? undefined : cancel}
            />
          )}
          {form === null && count && (
            <section ref={takeFocus} tabIndex={-1} className="card stack" aria-labelledby="todays-count">
              <h2 id="todays-count">Today's count</h2>
              <CashCountResult count={count} />
              <div className="row row--actions">
                <button ref={again} type="button" className="btn" onClick={() => countAgain(count)}>
                  Count again
                </button>
              </div>
            </section>
          )}
        </div>
      )}

      {can('sales') && <CashCountHistory />}
    </div>
  )
}
