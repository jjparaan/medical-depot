import { csvText, type CsvCell } from './csv'
import type { DailySales, PaymentRow, SalesDay, SalesTotals } from './types'
import { customerLabel, discountLabels, paymentLabel, sourceLabels } from '@/features/sales'
import { formatDateTime } from '@/shared/lib/format'

const figures = (t: SalesTotals): number[] => [t.salesCount, t.revenue, t.vatRemoved, t.discount, t.cost, t.profit]

/** A row per day as the server returned them, then the total. The cash difference is blank where nothing was counted. */
export const dailyRows = (report: DailySales): CsvCell[][] => [
  ['Date', 'Sales', 'Revenue', 'VAT removed', 'Discount', 'Cost', 'Profit', 'Cash difference'],
  ...report.days.map((day) => [day.date, ...figures(day), day.cash?.differenceNow ?? '']),
  ['Total', ...figures(report.total), ''],
]

/** Every sale of the day, voided ones included and marked. */
export const saleRows = (day: SalesDay): CsvCell[][] => [
  ['Time', 'Customer', 'Source', 'Discount', 'Status', 'Total', 'Sold by', 'Paid by', 'Reference'],
  ...day.sales.map((sale) => [
    formatDateTime(sale.soldAt),
    customerLabel(sale.customerName),
    sourceLabels[sale.source],
    sale.discountType ? discountLabels[sale.discountType] : '',
    sale.voided ? 'Voided' : 'Completed',
    sale.total,
    sale.soldBy,
    paymentLabel(sale.paymentMethod),
    csvText(sale.paymentReference ?? ''),
  ]),
]

export const paymentRows = (payments: PaymentRow[]): CsvCell[][] => [
  ['Paid by', 'Sales', 'Total'],
  ...payments.map((row) => [paymentLabel(row.method), row.salesCount, row.total]),
]

export const itemRows = (day: SalesDay): CsvCell[][] => [
  ['Product', 'Quantity', 'Revenue', 'Cost', 'Profit'],
  ...day.items.map((item) => [item.name, item.quantity, item.revenue, item.cost, item.profit]),
]
