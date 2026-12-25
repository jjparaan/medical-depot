import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { reportsApi } from './api'
import { DailySalesReport } from './DailySalesReport'
import { DemandVsStockReport } from './DemandVsStockReport'
import { InquiryVolumeReport } from './InquiryVolumeReport'
import { OpenInquiriesReport } from './OpenInquiriesReport'
import { RangeSelector } from './RangeSelector'
import { TopInquiredReport } from './TopInquiredReport'
import type { RangeValue } from './types'
import { useAuth } from '@/features/auth'
import { useGlide } from '@/shared/lib/useGlide'
import { Loading } from '@/shared/components/Loading'
import { useReveal } from '@/shared/lib/useSlow'

/** One tab per report. The first is shown when the address names none. */
const TABS = [
  { key: 'top', label: 'Top products' },
  { key: 'demand', label: 'Demand vs stock' },
  { key: 'volume', label: 'Inquiry volume' },
  { key: 'open', label: 'Open inquiries' },
  { key: 'sales', label: 'Daily sales' },
] as const

/**
 * The Reports module. One report at a time, named by `?report=`, so a refresh or Back keeps your place; only the report
 * shown is loaded. The period selector applies to the inquiry reports but Open inquiries, and survives a change of tab.
 * Daily sales is only there for someone who holds the sales permission, and picks its own dates.
 * The period choices come from /reports/options (System Config is not readable by every reader of Reports).
 */
export function ReportsPage() {
  const options = useQuery({ queryKey: ['admin', 'reports', 'options'], queryFn: reportsApi.options })
  const [chosen, setChosen] = useState<RangeValue | null>(null)
  const [params] = useSearchParams()
  const { can } = useAuth()
  const tabs = TABS.filter((item) => item.key !== 'sales' || can('sales'))
  const tab = tabs.find((item) => item.key === params.get('report'))?.key ?? TABS[0].key
  const tabLinks = useGlide<HTMLElement>(tab)

  const reveal = useReveal(options.isPending)

  if (options.isError) {
    return (
      <div className="stack">
        <h1 className="page-intro">Reports</h1>
        <div role="alert" className="alert alert--error stack">
          <p>Could not load the reports.</p>
          <button type="button" className="btn" onClick={() => void options.refetch()}>
            Retry
          </button>
        </div>
      </div>
    )
  }

  const range = chosen ?? options.data?.defaultDays
  // The heading is on screen from the start; the rest needs the period choices.
  return (
    <div className="stack">
      <h1 className="page-intro">Reports</h1>
      {options.data && range !== undefined ? (
        <div className={reveal ? 'stack reveal' : 'stack'}>
          <p className="muted page-intro">
            {tab === 'sales'
              ? 'What was sold, by day in Philippine time. Voided sales are left out of totals.'
              : 'Where customer interest is. An inquiry is interest, not a sale, so these figures are demand, not revenue.'}
          </p>
          <nav ref={tabLinks} className="tabs glide" aria-label="Reports">
            {tabs.map((item) => (
              <Link
                key={item.key}
                to={{ search: item.key === TABS[0].key ? '' : `?report=${item.key}` }}
                aria-current={item.key === tab ? 'page' : undefined}
              >
                {item.label}
              </Link>
            ))}
          </nav>
          {tab !== 'open' && tab !== 'sales' && <RangeSelector rangeDays={options.data.rangeDays} value={range} onChange={setChosen} />}
          {tab === 'top' && <TopInquiredReport range={range} />}
          {tab === 'demand' && <DemandVsStockReport range={range} />}
          {tab === 'volume' && <InquiryVolumeReport range={range} />}
          {tab === 'open' && <OpenInquiriesReport />}
          {tab === 'sales' && <DailySalesReport />}
        </div>
      ) : (
        <Loading label="Loading reports…" shape="table" />
      )}
    </div>
  )
}
