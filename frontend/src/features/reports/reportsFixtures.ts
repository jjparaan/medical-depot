import type { CashCount } from '@/features/sales'
import type { MockRequest } from '@/shared/test/mockApi'
import type {
  DailySales,
  DemandStockRow,
  InquiryVolume,
  OpenInquiries,
  ReportOptions,
  SalesDay,
  TopInquiredRow,
} from './types'

export const ROUTES = {
  options: 'GET /api/admin/reports/options',
  top: 'GET /api/admin/reports/top-inquired',
  demand: 'GET /api/admin/reports/demand-vs-stock',
  volume: 'GET /api/admin/reports/inquiry-volume',
  open: 'GET /api/admin/reports/open-inquiries',
  dailySales: 'GET /api/admin/reports/sales',
  /** The day `salesDay()` describes. */
  salesDay: 'GET /api/admin/reports/sales/2026-12-24',
  storeInfo: 'GET /api/admin/sales/store-info',
} as const

export const reportOptions = (overrides: Partial<ReportOptions> = {}): ReportOptions => ({
  rangeDays: [7, 30, 90],
  defaultDays: 30,
  ...overrides,
})

export const topRows = (): TopInquiredRow[] => [
  { productId: 'p1', name: 'Paracetamol 500mg', inquiries: 12, units: 30, previousInquiries: 8 },
  { productId: 'p2', name: 'Digital Thermometer', inquiries: 9, units: 11, previousInquiries: 12 },
  { productId: 'p3', name: 'Blood Pressure Monitor', inquiries: 4, units: 4, previousInquiries: 0 },
  { productId: 'p4', name: 'Face Masks (50 pcs)', inquiries: 3, units: 9, previousInquiries: 3 },
]

export const demandRows = (): DemandStockRow[] => [
  { productId: 'p3', sku: 'BPM-1', name: 'Blood Pressure Monitor', stockOnHand: 0, reorderLevel: 3, status: 'Out', inquiries: 4, units: 4 },
  { productId: 'p1', sku: 'PARA-500', name: 'Paracetamol 500mg', stockOnHand: 4, reorderLevel: 10, status: 'Low', inquiries: 12, units: 30 },
]

/** Daily buckets: 7 Dec 2, 8 Dec 0, 9 Dec 5 (Monday first in the weekday counts). */
export const volumeData = (): InquiryVolume => ({
  total: 7,
  granularity: 'Day',
  buckets: [
    { start: '2026-12-07', count: 2 },
    { start: '2026-12-08', count: 0 },
    { start: '2026-12-09', count: 5 },
  ],
  weekdays: [2, 0, 5, 0, 0, 0, 0],
  previousTotal: 3,
})

export const weeklyVolumeData = (): InquiryVolume => ({
  total: 4,
  granularity: 'Week',
  buckets: [
    { start: '2026-11-30', count: 1 },
    { start: '2026-12-07', count: 3 },
  ],
  weekdays: [1, 1, 1, 1, 0, 0, 0],
  previousTotal: null,
})

export const openReport = (): OpenInquiries => ({
  under1Day: 3,
  oneToThreeDays: 2,
  threeToSevenDays: 1,
  sevenDaysOrMore: 1,
  oldest: [
    { id: 'i1', customerName: 'Ana Reyes', status: 'Contacted', createdAt: '2026-11-20T02:00:00Z', ageHours: 480, itemCount: 2 },
    { id: 'i2', customerName: 'Ben Cruz', status: 'New', createdAt: '2026-12-05T02:00:00Z', ageHours: 100, itemCount: 1 },
  ],
})

/** Three days, newest first; the middle one had no sales. */
export const dailySales = (): DailySales => ({
  from: '2026-12-22',
  to: '2026-12-24',
  days: [
    { date: '2026-12-24', salesCount: 2, revenue: 1280, vatRemoved: 12, discount: 20, cost: 700, profit: 580,
      cash: { difference: -20, differenceNow: -20, salesChanged: false } },
    { date: '2026-12-23', salesCount: 0, revenue: 0, vatRemoved: 0, discount: 0, cost: 0, profit: 0, cash: null },
    { date: '2026-12-22', salesCount: 1, revenue: 500, vatRemoved: 0, discount: 0, cost: 300, profit: 200,
      cash: { difference: 0, differenceNow: 50, salesChanged: true } },
  ],
  total: { salesCount: 3, revenue: 1780, vatRemoved: 12, discount: 20, cost: 1000, profit: 780 },
  payments: [
    { method: 'Cash', salesCount: 1, total: 80 },
    { method: 'BankTransfer', salesCount: 1, total: 1200 },
    { method: null, salesCount: 1, total: 500 },
  ],
})

/** Two completed sales and one voided, oldest first. */
export const salesDay = (): SalesDay => ({
  date: '2026-12-24',
  total: { salesCount: 2, revenue: 1280, vatRemoved: 12, discount: 20, cost: 700, profit: 580 },
  sales: [
    { id: 's1', soldAt: '2026-12-24T01:15:00Z', customerName: 'Ana Reyes', source: 'Inquiry', discountType: 'Senior', voided: false, total: 80, soldBy: 'Olive Owner', paymentMethod: 'Cash', paymentReference: null },
    { id: 's2', soldAt: '2026-12-24T03:30:00Z', customerName: null, source: 'WalkIn', discountType: null, voided: true, total: 999, soldBy: 'Sam Staff', paymentMethod: null, paymentReference: null },
    { id: 's3', soldAt: '2026-12-24T06:45:00Z', customerName: 'Ben Cruz', source: 'Phone', discountType: null, voided: false, total: 1200, soldBy: 'Sam Staff', paymentMethod: 'GCash', paymentReference: 'GC-778' },
  ],
  items: [
    { productId: 'p3', name: 'Blood Pressure Monitor', quantity: 1, revenue: 1200, cost: 650, profit: 550 },
    { productId: 'p1', name: 'Paracetamol 500mg', quantity: 4, revenue: 80, cost: 50, profit: 30 },
  ],
  discounts: [
    { type: 'Senior', salesCount: 1, vatRemoved: 12, discount: 20 },
    { type: 'Pwd', salesCount: 0, vatRemoved: 0, discount: 0 },
  ],
  payments: [
    { method: 'Cash', salesCount: 1, total: 80 },
    { method: 'GCash', salesCount: 1, total: 1200 },
  ],
  cashCount: null,
})

/** A count of 24 December that came out ₱20 short. */
export const cashCount = (overrides: Partial<CashCount> = {}): CashCount => ({
  date: '2026-12-24',
  attempt: 1,
  bills1000: 1, bills500: 0, bills200: 0, bills100: 0, bills50: 1, bills20: 0,
  coins: 10,
  startingCash: 1000,
  cashOut: 0,
  cashOutReason: null,
  cashSales: 80,
  refunds: 0,
  expected: 1080,
  counted: 1060,
  difference: -20,
  countedBy: 'Sam Staff',
  countedAt: '2026-12-24T10:00:00Z',
  salesChanged: false,
  differenceNow: -20,
  ...overrides,
})

type Handler = (request: MockRequest) => unknown

/** Routes for every report endpoint; pass overrides to change or fail one. */
export const reportsServer = (overrides: Record<string, Handler> = {}): Record<string, Handler> => ({
  [ROUTES.options]: () => reportOptions(),
  [ROUTES.top]: () => topRows(),
  [ROUTES.demand]: () => demandRows(),
  [ROUTES.volume]: () => volumeData(),
  [ROUTES.open]: () => openReport(),
  [ROUTES.dailySales]: () => dailySales(),
  [ROUTES.salesDay]: () => salesDay(),
  [ROUTES.storeInfo]: () => ({ storeName: 'Botica Uno', storeAddress: '', storeTin: '', vatRegistered: true }),
  ...overrides,
})
