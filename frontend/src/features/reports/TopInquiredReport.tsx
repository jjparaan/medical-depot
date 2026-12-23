import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useAuth } from '@/features/auth'
import { reportsApi } from './api'
import { downloadCsv } from './csv'
import { changeText, rangeLabel, rangeSlug } from './format'
import { ReportSection } from './ReportSection'
import { SortableHeader } from '@/shared/components/SortableHeader'
import { SortSelect } from '@/shared/components/SortSelect'
import { sortRows, type Sort, type SortColumn } from '@/shared/lib/sorting'
import type { RangeValue, TopInquiredRow } from './types'

type SortKey = 'rank' | 'product' | 'inquiries' | 'units' | 'change'

const columns: SortColumn<SortKey>[] = [
  { key: 'rank', label: 'Rank' },
  { key: 'product', label: 'Product' },
  { key: 'inquiries', label: 'Inquiries', className: 'num' },
  { key: 'units', label: 'Units', className: 'num' },
  { key: 'change', label: 'Change' },
]
const sortValues: Record<SortKey, (row: TopInquiredRow, index: number) => string | number | null> = {
  rank: (_, index) => index,
  product: (row) => row.name,
  inquiries: (row) => row.inquiries,
  units: (row) => row.units,
  // The difference from the period before; for all time there is none.
  change: (row) => (row.previousInquiries === null ? null : row.inquiries - row.previousInquiries),
}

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
  const [sort, setSort] = useState<Sort<SortKey>>({ by: 'rank', dir: 'asc' })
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
        <>
          <SortSelect id="top-inquired-sort" columns={columns} sort={sort} onSort={setSort} phoneOnly />
          <table className="report-table">
            <caption className="sr-only">Most inquired products, {rangeLabel(range)}</caption>
            <thead>
              <tr>
                {columns.map((column) => (
                  <SortableHeader key={column.key} column={column} sort={sort} onSort={setSort} />
                ))}
              </tr>
            </thead>
            <tbody>
              {sortRows(rows, sort, sortValues).map((row) => (
                <tr key={row.productId}>
                  <td data-label="Rank">{rows.indexOf(row) + 1}</td>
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
        </>
      )}
    </ReportSection>
  )
}
