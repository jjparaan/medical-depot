import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { useAuth } from '@/features/auth'
import { reportsApi } from './api'
import { downloadCsv } from './csv'
import { changeText, rangeLabel, rangeSlug } from './format'
import { ReportSection } from './ReportSection'
import type { RangeValue, TopInquiredRow } from './types'

/** Words first; the arrow is decoration for a glance (it is hidden from screen readers). */
function Change({ row }: { row: TopInquiredRow }) {
  const text = changeText(row.inquiries, row.previousInquiries)
  const previous = row.previousInquiries
  if (previous === null || previous === 0 || row.inquiries === previous) return <>{text}</>
  const up = row.inquiries > previous
  return (
    <span className={`change ${up ? 'change--up' : 'change--down'}`}>
      <span aria-hidden="true">{up ? '▲' : '▼'}</span> {text}
    </span>
  )
}

/** The products on the most inquiries in the period (an inquiry is interest, not a sale). */
export function TopInquiredReport({ range }: { range: RangeValue }) {
  const { can } = useAuth()
  const query = useQuery({ queryKey: ['admin', 'reports', 'top-inquired', range], queryFn: () => reportsApi.topInquired(range) })

  return (
    <ReportSection
      id="top-inquired"
      title="Most inquired products"
      intro="Products on the most customer inquiries in the period, with how that compares to the period before. Closed inquiries count too."
      query={query}
      isEmpty={(rows) => rows.length === 0}
      emptyText="No inquiries in this period."
      onExport={(rows) =>
        downloadCsv(`most-inquired-${rangeSlug(range)}.csv`, [
          ['Rank', 'Product', 'Inquiries', 'Units', 'Inquiries in the previous period'],
          ...rows.map((row, index) => [index + 1, row.name, row.inquiries, row.units, row.previousInquiries ?? '']),
        ])
      }
    >
      {(rows) => (
        <table className="report-table">
          <caption className="sr-only">Most inquired products, {rangeLabel(range)}</caption>
          <thead>
            <tr>
              <th scope="col">Rank</th>
              <th scope="col">Product</th>
              <th scope="col" className="num">Inquiries</th>
              <th scope="col" className="num">Units</th>
              <th scope="col">Change</th>
            </tr>
          </thead>
          <tbody>
            {rows.map((row, index) => (
              <tr key={row.productId}>
                <td data-label="Rank">{index + 1}</td>
                <th scope="row">
                  {can('products') ? (
                    <Link to={`/admin/products/${row.productId}`} className="tap-link">{row.name}</Link>
                  ) : (
                    row.name
                  )}
                </th>
                <td data-label="Inquiries" className="num">{row.inquiries}</td>
                <td data-label="Units" className="num">{row.units}</td>
                <td data-label="Change"><Change row={row} /></td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </ReportSection>
  )
}
