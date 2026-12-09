import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { useAuth } from '@/features/auth'
import { reportsApi } from './api'
import { downloadCsv } from './csv'
import { countLabel, formatAge, formatPhilippineDateTime } from './format'
import { ReportSection } from './ReportSection'
import type { OpenInquiries } from './types'

const buckets = (data: OpenInquiries): [label: string, count: number][] => [
  ['Under 1 day', data.under1Day],
  ['1 to 3 days', data.oneToThreeDays],
  ['3 to 7 days', data.threeToSevenDays],
  ['7 days or more', data.sevenDaysOrMore],
]

/** Open (New or Contacted) inquiries by how long they have waited. It is about now, so the period selector does not apply. */
export function OpenInquiriesReport() {
  const { can } = useAuth()
  const query = useQuery({ queryKey: ['admin', 'reports', 'open-inquiries'], queryFn: reportsApi.openInquiries })

  return (
    <ReportSection
      id="open-inquiries"
      title="Open inquiries by age"
      intro="New and Contacted inquiries by how long they have waited. This report is not affected by the period above."
      query={query}
      isEmpty={(data) => buckets(data).every(([, count]) => count === 0)}
      emptyText="No open inquiries."
      onExport={(data) =>
        downloadCsv('open-inquiries.csv', [
          ['Waiting', 'Open inquiries'],
          ...buckets(data),
          [],
          ['Customer', 'Status', 'Received', 'Waiting (hours)', 'Items'],
          ...data.oldest.map((row) => [row.customerName, row.status, formatPhilippineDateTime(row.createdAt), row.ageHours, row.itemCount]),
        ])
      }
    >
      {(data) => (
        <div className="stack">
          <div className="grid grid--stats">
            {buckets(data).map(([label, count]) => (
              <section key={label} aria-label={label} className="card">
                <div className="muted">{label}</div>
                <div className="stat-value">{count}</div>
              </section>
            ))}
          </div>
          <h3>Oldest open inquiries</h3>
          <ul className="list-grid" aria-label="Oldest open inquiries">
            {data.oldest.map((row) => (
              <li key={row.id} className="card row row--between">
                <span>
                  {can('inquiries') ? (
                    <Link to="/admin/inquiries" className="tap-link">{row.customerName}</Link>
                  ) : (
                    row.customerName
                  )}{' '}
                  <span className="badge">{row.status}</span>
                </span>
                <span className="muted">
                  waiting {formatAge(row.ageHours)} · {countLabel(row.itemCount, 'item', 'items')}
                </span>
              </li>
            ))}
          </ul>
        </div>
      )}
    </ReportSection>
  )
}
