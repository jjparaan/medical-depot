import { api } from '@/shared/api/client'
import type { Paged } from '@/shared/api/types'
import type {
  Order,
  OrderAction,
  OrderInput,
  OrderSummary,
  ProductOption,
  PurchaseOrderStatus,
  ReceiptLineInput,
  Supplier,
  SupplierInput,
} from './types'

const orderPath = (id: string) => `/admin/purchase-orders/${encodeURIComponent(id)}`

export const purchasingApi = {
  suppliers: () => api<Supplier[]>('/admin/suppliers'),
  createSupplier: (input: SupplierInput) => api<Supplier>('/admin/suppliers', { method: 'POST', body: input }),
  updateSupplier: (id: string, input: SupplierInput) =>
    api<Supplier>(`/admin/suppliers/${encodeURIComponent(id)}`, { method: 'PUT', body: input }),
  orders: (params: { status?: PurchaseOrderStatus; search?: string; page: number; sort?: string; dir?: string }) =>
    api<Paged<OrderSummary>>('/admin/purchase-orders', { query: params }),
  order: (id: string) => api<Order>(orderPath(id)),
  createOrder: (input: OrderInput) => api<Order>('/admin/purchase-orders', { method: 'POST', body: input }),
  updateOrder: (id: string, input: OrderInput) => api<Order>(orderPath(id), { method: 'PUT', body: input }),
  changeStatus: (id: string, action: OrderAction) => api<Order>(`${orderPath(id)}/${action}`, { method: 'POST' }),
  receive: (id: string, lines: ReceiptLineInput[]) =>
    api<Order>(`${orderPath(id)}/receipts`, { method: 'POST', body: { lines } }),
  productOptions: (search: string) => api<ProductOption[]>('/admin/purchase-orders/product-options', { query: { search } }),
}
