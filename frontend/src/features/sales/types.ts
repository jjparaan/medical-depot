export type SaleStatus = 'Completed' | 'Voided'
/** Where a sale came from. `Inquiry` is set by the server for a sale recorded from an inquiry. */
export type SaleSource = 'WalkIn' | 'Phone' | 'Chat' | 'Other' | 'Inquiry'
export type WalkInSource = Exclude<SaleSource, 'Inquiry'>

export type DiscountType = 'Senior' | 'Pwd'

/** How a sale was paid. */
export type PaymentMethod = 'Cash' | 'GCash' | 'Maya' | 'Card' | 'BankTransfer' | 'Other'

/** The payment sent with a sale; cash has no reference. */
export interface PaymentClaim {
  paymentMethod: PaymentMethod
  paymentReference?: string
}

/** The claim sent with a sale. */
export interface Discount {
  type: DiscountType
  name: string
  idNumber: string
}

/** What the slip prints about the store, and whether senior/PWD discount can be given: null while the VAT question is unanswered. */
export interface StoreInfo {
  storeName: string
  storeAddress: string
  storeTin: string
  vatRegistered: boolean | null
}

export interface SaleLine {
  productId: string
  productName: string
  quantity: number
  unitPrice: number
  /** What was charged: quantity times unit price, less the two amounts below. */
  lineTotal: number
  vatRemoved: number
  discountAmount: number
}

export interface Sale {
  id: string
  /** Null for a sale that did not come from an inquiry. */
  inquiryId: string | null
  source: SaleSource
  /** The inquiry's customer for an inquiry sale; otherwise what was entered, if anything. */
  customerName: string | null
  status: SaleStatus
  total: number
  soldAt: string
  soldBy: string
  voidedAt: string | null
  voidedBy: string | null
  voidReason: string | null
  lines: SaleLine[]
  discountType: DiscountType | null
  discountName: string | null
  /** Also null on an older sale shown, on an inquiry, to someone who may only see today's ID numbers. */
  discountIdNumber: string | null
  invoiceNumber: string | null
  vatRemoved: number
  discountAmount: number
  /** Null on a sale recorded before the method was asked for. */
  paymentMethod: PaymentMethod | null
  paymentReference: string | null
}

/** One row of the Sales list. */
export interface SaleSummary {
  id: string
  source: SaleSource
  status: SaleStatus
  customerName: string | null
  inquiryId: string | null
  total: number
  units: number
  soldAt: string
  soldBy: string
  discountType: DiscountType | null
  paymentMethod: PaymentMethod | null
}

/** A product as the New sale form offers it; `available` leaves out expired stock. */
export interface SaleProductOption {
  id: string
  name: string
  sku: string
  price: number
  available: number
  discountEligible: boolean
}

/** A sale without an inquiry. The client creates the id, so sending it again cannot sell twice. */
export interface RecordWalkInSale extends PaymentClaim {
  id: string
  source: WalkInSource
  customerName: string | null
  lines: { productId: string; quantity: number; unitPrice: number }[]
  discount?: Discount
  invoiceNumber?: string
}

/** One inquiry line prefilled for the Mark as sold dialog: the asked quantity, the current price and the stock on hand. */
export interface SaleDraftItem {
  inquiryItemId: string
  productId: string
  productName: string
  quantity: number
  unitPrice: number
  onHand: number
  discountEligible: boolean
}

export interface SaleDraft {
  items: SaleDraftItem[]
}

export interface RecordSaleLine {
  inquiryItemId: string
  quantity: number
  unitPrice: number
}

export type SalesPeriod = 'today' | '7d' | 'month' | 'all'

export interface SalesSummary {
  period: SalesPeriod
  from: string | null
  revenue: number
  cost: number
  profit: number
  margin: number | null
  salesCount: number
}

/** A saved count of the cash drawer, with the sum it was compared with. */
export interface CashCount {
  date: string
  /** 1 for the first count of the day; a recount adds one. */
  attempt: number
  bills1000: number
  bills500: number
  bills200: number
  bills100: number
  bills50: number
  bills20: number
  coins: number
  startingCash: number
  cashOut: number
  cashOutReason: string | null
  /** As compared with when counted, like the refunds, expected amount and difference. */
  cashSales: number
  refunds: number
  expected: number
  counted: number
  difference: number
  countedBy: string
  countedAt: string
  /** The day's cash sales or refunds differ now from those compared with. */
  salesChanged: boolean
  differenceNow: number
}

/** What the cash count page starts from; no expected amount until the day is counted. */
export interface TodaysCashCount {
  date: string
  defaultStartingCash: number
  count: CashCount | null
}

/** What is sent to save a count. */
export interface CashCountInput {
  date: string
  /** The attempt a recount replaces; null for the first count of the day. */
  replaces: number | null
  bills1000: number
  bills500: number
  bills200: number
  bills100: number
  bills50: number
  bills20: number
  coins: number
  startingCash: number
  cashOut: number
  cashOutReason: string | null
}
