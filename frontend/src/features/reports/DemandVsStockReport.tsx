import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useAuth } from '@/features/auth'
import { reportsApi } from './api'
import { downloadCsv } from './csv'
import { rangeLabel, rangeSlug } from './format'
import { ReportSection } from './ReportSection'
import { SortableHeader } from '@/shared/components/SortableHeader'
import { SortSelect } from '@/shared/components/SortSelect'
import { sortRows, type Sort, type SortColumn } from '@/shared/lib/sorting'
import type { DemandStockRow, RangeValue } from './types'

type SortKey = 'product' | 'status' | 'stock' | 'reorder' | 'inquiries' | 'units'

const columns: SortColumn<SortKey>[] = [
  { key: 'product', label: 'Product' },
  { key: 'status', label: 'Status' },
  { key: 'stock', label: 'Stock on hand', className: 'num' },
  { key: 'reorder', label: 'Reorder level', className: 'num' },
  { key: 'inquiries', label: 'Inquiries', className: 'num' },
  { key: 'units', label: 'Units', className: 'num' },
]
const sortValues: Record<SortKey, (row: DemandStockRow, index: number) => string | number | null> = {
  product: (row) => row.name,
  status: (row) => (row.status === 'Out' ? 0 : 1), // out of stock first, the server's own order
  stock: (row) => row.stockOnHand,
  reorder: (row) => row.reorderLevel,
  inquiries: (row) => row.inquiries,
  units: (row) => row.units,
}

const statusText = (row: DemandStockRow) => (row.status === 'Out' ? 'Out of stock' : 'Low stock')

/** Products customers asked about that the shop cannot (or soon cannot) supply: the restocking list. */
export function DemandVsStockReport({ range }: { range: RangeValue }) {
  const { can } = useAuth()
  const [sort, setSort] = useState<Sort<SortKey>>({ by: 'status', dir: 'asc' })
  const query = useQuery({ queryKey: ['admin', 'reports', 'demand-vs-stock', range], queryFn: () => reportsApi.demandVsStock(range) })

  return (
    <ReportSection
      id="demand-vs-stock"
      title="Demand vs stock"
      intro="Products customers inquired about in the period that are out of stock or at or below their reorder level. Out of stock comes first."
      query={query}
      isEmpty={(rows) => rows.length === 0}
      emptyText="Nothing inquired about in this period is out of stock or low."
      onExport={(rows) =>
        downloadCsv(`demand-vs-stock-${rangeSlug(range)}.csv`, [
          ['Product', 'SKU', 'Status', 'Stock on hand', 'Reorder level', 'Inquiries', 'Units'],
          ...rows.map((row) => [row.name, row.sku, statusText(row), row.stockOnHand, row.reorderLevel, row.inquiries, row.units]),
        ])
      }
    >
      {(rows) => (
        <>
          <SortSelect id="demand-sort" columns={columns} sort={sort} onSort={setSort} phoneOnly />
          <table className="report-table">
            <caption className="sr-only">Inquired products that are out of stock or low, {rangeLabel(range)}</caption>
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
                  <th scope="row">
                    {can('products') ? (
                      <Link to={`/admin/products/${row.productId}`} className="tap-link">{row.name}</Link>
                    ) : (
                      row.name
                    )}{' '}
                    <span className="muted">({row.sku})</span>
                  </th>
                  <td data-label="Status">
                    <span className={row.status === 'Out' ? 'badge badge--bad' : 'badge badge--rx'}>{statusText(row)}</span>
                  </td>
                  <td data-label="Stock on hand" className="num">{row.stockOnHand}</td>
                  <td data-label="Reorder level" className="num">{row.reorderLevel}</td>
                  <td data-label="Inquiries" className="num">{row.inquiries}</td>
                  <td data-label="Units" className="num">{row.units}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
    </ReportSection>
  )
}
