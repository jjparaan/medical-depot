import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { useAuth } from '@/features/auth'
import { reportsApi } from './api'
import { downloadCsv } from './csv'
import { rangeLabel, rangeSlug } from './format'
import { ReportSection } from './ReportSection'
import type { DemandStockRow, RangeValue } from './types'

const statusText = (row: DemandStockRow) => (row.status === 'Out' ? 'Out of stock' : 'Low stock')

/** Products customers asked about that the shop cannot (or soon cannot) supply: the restocking list. */
export function DemandVsStockReport({ range }: { range: RangeValue }) {
  const { can } = useAuth()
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
        <table className="report-table">
          <caption className="sr-only">Inquired products that are out of stock or low, {rangeLabel(range)}</caption>
          <thead>
            <tr>
              <th scope="col">Product</th>
              <th scope="col">Status</th>
              <th scope="col" className="num">Stock on hand</th>
              <th scope="col" className="num">Reorder level</th>
              <th scope="col" className="num">Inquiries</th>
              <th scope="col" className="num">Units</th>
            </tr>
          </thead>
          <tbody>
            {rows.map((row) => (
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
      )}
    </ReportSection>
  )
}
