import { useQuery } from '@tanstack/react-query'
import { reportsApi } from './api'
import { downloadCsv } from './csv'
import { WEEKDAYS, countLabel, formatBucketLabel, rangeSlug } from './format'
import { ReportSection } from './ReportSection'
import type { RangeValue } from './types'

/** How many inquiries arrived, per day or per week, as CSS bars with the count beside each. Dates are Philippine time. */
export function InquiryVolumeReport({ range }: { range: RangeValue }) {
  const query = useQuery({ queryKey: ['admin', 'reports', 'inquiry-volume', range], queryFn: () => reportsApi.inquiryVolume(range) })

  return (
    <ReportSection
      id="inquiry-volume"
      title="Inquiry volume"
      intro="Inquiries received per day (up to 31 days) or per week (Monday start), in Philippine time. The first bar can cover only part of a day or week."
      query={query}
      isEmpty={(data) => data.total === 0}
      emptyText="No inquiries in this period."
      onExport={(data) =>
        downloadCsv(`inquiry-volume-${rangeSlug(range)}.csv`, [
          ['Period start', 'Inquiries'],
          ...data.buckets.map((bucket) => [bucket.start, bucket.count]),
          [],
          ['Weekday', 'Inquiries'],
          ...data.weekdays.map((count, index) => [WEEKDAYS[index], count]),
        ])
      }
    >
      {(data) => {
        const max = Math.max(...data.buckets.map((bucket) => bucket.count), 1)
        return (
          <div className="stack">
            <p>{countLabel(data.total, 'inquiry', 'inquiries')} in this period.</p>
            {/* A long series scrolls; the region is focusable so the keyboard can scroll it. */}
            <div className="vol-scroll" role="region" aria-label="Inquiries over time" tabIndex={0}>
              <ol className="vol-list">
                {data.buckets.map((bucket) => {
                  const label = formatBucketLabel(bucket.start, data.granularity)
                  return (
                    <li key={bucket.start} className="vol-row" aria-label={`${label}: ${countLabel(bucket.count, 'inquiry', 'inquiries')}`}>
                      <span className="vol-label" aria-hidden="true">{label}</span>
                      <span className="vol-track" aria-hidden="true">
                        <span className="vol-bar" style={{ width: `${(bucket.count / max) * 100}%` }} />
                      </span>
                      <span className="vol-count" aria-hidden="true">{bucket.count}</span>
                    </li>
                  )
                })}
              </ol>
            </div>
            <table className="weekday-table">
              <caption className="sr-only">Inquiries by weekday</caption>
              <thead>
                <tr>
                  {WEEKDAYS.map((day) => (
                    <th key={day} scope="col">{day}</th>
                  ))}
                </tr>
              </thead>
              <tbody>
                <tr>
                  {data.weekdays.map((count, index) => (
                    <td key={WEEKDAYS[index]}>{count}</td>
                  ))}
                </tr>
              </tbody>
            </table>
          </div>
        )
      }}
    </ReportSection>
  )
}
