import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { salesApi } from './api'
import type { SalesPeriod } from './types'
import { useAuth } from '@/features/auth'
import { formatMoney } from '@/shared/lib/format'

const periods: { label: string; value: SalesPeriod }[] = [
  { label: 'Today', value: 'today' },
  { label: '7 days', value: '7d' },
  { label: 'This month', value: 'month' },
  { label: 'All time', value: 'all' },
]

function Stat({ label, value, hint }: { label: string; value: string; hint?: string }) {
  return (
    <section aria-label={label} className="card">
      <div className="muted">{label}</div>
      <div className="stat-value">{value}</div>
      {hint && <div className="muted">{hint}</div>}
    </section>
  )
}

/** A fraction as a percentage: no decimals when whole (0.4 -> "40%"), otherwise one (0.3333 -> "33.3%"). */
function formatMargin(margin: number) {
  return `${Math.round(margin * 1000) / 10}%`
}

/** Revenue, profit and sales count for a period. Shown only to someone who holds the sales permission. */
export function SalesSummarySection() {
  const { can } = useAuth()
  return can('sales') ? <Cards /> : null
}

function Cards() {
  const [period, setPeriod] = useState<SalesPeriod>('month')
  const summary = useQuery({
    queryKey: ['admin', 'sales', 'summary', period],
    queryFn: () => salesApi.summary(period),
    placeholderData: keepPreviousData,
  })

  return (
    <div className="stack">
      <h2>Sales</h2>

      <div className="chips" role="group" aria-label="Sales period">
        {periods.map((option) => (
          <button
            key={option.value}
            type="button"
            className="chip"
            aria-pressed={period === option.value}
            onClick={() => setPeriod(option.value)}
          >
            {option.label}
          </button>
        ))}
      </div>

      {summary.isPending && <p role="status">Loading sales…</p>}
      {summary.isError && (
        <div role="alert" className="alert alert--error">
          Could not load sales figures.
        </div>
      )}
      {summary.data && (
        <div className="grid grid--stats">
          <Stat label="Revenue" value={formatMoney(summary.data.revenue)} />
          <Stat
            label="Profit"
            value={formatMoney(summary.data.profit)}
            hint={summary.data.margin === null ? undefined : `${formatMargin(summary.data.margin)} margin`}
          />
          <Stat label="Sales" value={String(summary.data.salesCount)} />
        </div>
      )}
    </div>
  )
}
