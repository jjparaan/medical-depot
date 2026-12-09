import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { reportsApi } from './api'
import { DemandVsStockReport } from './DemandVsStockReport'
import { InquiryVolumeReport } from './InquiryVolumeReport'
import { OpenInquiriesReport } from './OpenInquiriesReport'
import { RangeSelector } from './RangeSelector'
import { TopInquiredReport } from './TopInquiredReport'
import type { RangeValue } from './types'

/**
 * The Reports module. The period selector applies to the first three reports; each report loads and fails on its own.
 * The choices come from /reports/options (System Config is not readable by every reader of Reports).
 */
export function ReportsPage() {
  const options = useQuery({ queryKey: ['admin', 'reports', 'options'], queryFn: reportsApi.options })
  const [chosen, setChosen] = useState<RangeValue | null>(null)

  if (options.isPending) return <p role="status">Loading reports…</p>
  if (options.isError) {
    return (
      <div role="alert" className="alert alert--error stack">
        <p>Could not load the reports.</p>
        <button type="button" className="btn" onClick={() => void options.refetch()}>
          Retry
        </button>
      </div>
    )
  }

  const range = chosen ?? options.data.defaultDays
  return (
    <div className="stack">
      <h1>Reports</h1>
      <p className="muted">Where customer interest is. An inquiry is interest, not a sale, so these figures are demand, not revenue.</p>
      <RangeSelector rangeDays={options.data.rangeDays} value={range} onChange={setChosen} />
      <TopInquiredReport range={range} />
      <DemandVsStockReport range={range} />
      <InquiryVolumeReport range={range} />
      <OpenInquiriesReport />
    </div>
  )
}
