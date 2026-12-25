import type { Order, OrderSummary, ProductOption, Supplier } from '@/features/purchasing'
import type { AuditEntry, AuditFilters } from '@/features/audit'
import type { Inquiry, InquiryNote } from '@/features/inquiries'
import type { AdminProduct, Category } from '@/features/products'
import type { RolesMatrix } from '@/features/roles'
import type { SystemSetting } from '@/features/settings'
import type { Sale, SaleDraft, SaleProductOption, SaleSummary, StoreInfo } from '@/features/sales'
import type { CatalogCategory, CatalogProduct } from '@/features/catalog'
import type { Paged } from '@/shared/api/types'

export function catalogProduct(overrides: Partial<CatalogProduct> = {}): CatalogProduct {
  return {
    id: '00000000-0000-4000-8000-0000000000b1',
    slug: 'paracetamol-500mg-tablet',
    name: 'Paracetamol 500mg Tablet',
    genericName: 'Paracetamol',
    manufacturer: 'Generic Pharma',
    description: 'Relieves mild pain and fever.',
    categoryId: '00000000-0000-4000-8000-0000000000c1',
    categoryName: 'Pain Relief',
    productType: 'Pharmacy',
    price: 4.5,
    isPrescriptionOnly: false,
    imageUrl: null,
    inStock: true,
    ...overrides,
  }
}

export function catalogCategory(overrides: Partial<CatalogCategory> = {}): CatalogCategory {
  return { id: '00000000-0000-4000-8000-0000000000c1', name: 'Pain Relief', slug: 'pain-relief', productCount: 3, ...overrides }
}

export function paged<T>(items: T[], overrides: Partial<Paged<T>> = {}): Paged<T> {
  return { items, total: items.length, page: 1, pageSize: 12, ...overrides }
}

export function adminCategory(overrides: Partial<Category> = {}): Category {
  return { id: '00000000-0000-4000-8000-0000000000c1', name: 'Pain Relief', slug: 'pain-relief', ...overrides }
}

export function adminProduct(overrides: Partial<AdminProduct> = {}): AdminProduct {
  return {
    id: '00000000-0000-4000-8000-0000000000a1',
    sku: 'PCM500',
    name: 'Paracetamol 500mg Tablet',
    slug: 'paracetamol-500mg-tablet',
    genericName: 'Paracetamol',
    manufacturer: 'Generic Pharma',
    description: null,
    categoryId: '00000000-0000-4000-8000-0000000000c1',
    categoryName: 'Pain Relief',
    productType: 'Pharmacy',
    price: 4.5,
    costPrice: 2.8,
    isPrescriptionOnly: false,
    isPublished: true,
    imageUrl: null,
    reorderLevel: 50,
    stockOnHand: 120,
    onOrder: 0,
    tracksExpiry: false,
    seniorPwdDiscount: true,
    createdAt: '2026-01-01T00:00:00Z',
    updatedAt: '2026-01-01T00:00:00Z',
    ...overrides,
  }
}

export function systemSetting(overrides: Partial<SystemSetting> = {}): SystemSetting {
  return {
    id: '00000000-0000-4000-8000-0000000000d1',
    name: 'admin_products_page_size',
    value: '20',
    remarks: 'Products per page.',
    modifiedOn: '2026-12-04T07:45:00Z',
    ...overrides,
  }
}

/** Three built-in-style settings in the order the API returns them (by name). */
export function systemSettings(): SystemSetting[] {
  return [
    systemSetting({ id: 's1', name: 'admin_products_page_size', value: '20', remarks: 'Products per page.' }),
    systemSetting({ id: 's2', name: 'dashboard_low_stock_list_size', value: '10', remarks: 'Low-stock rows.', modifiedOn: '2026-12-05T01:00:00Z' }),
    systemSetting({ id: 's3', name: 'stock_history_rows', value: '200', remarks: null, modifiedOn: '2026-12-06T09:30:00Z' }),
  ]
}

/** The access matrix the API returns with the default grants (SuperAdmin first, all four roles). */
export function rolesMatrix(): RolesMatrix {
  return {
    permissions: [
      { key: 'dashboard', label: 'Dashboard', description: 'Stock and inquiry summary figures.', superAdminOnly: false, ownerOrAbove: false },
      { key: 'products', label: 'Products', description: 'Products, categories and stock movements.', superAdminOnly: false, ownerOrAbove: false },
      { key: 'inquiries', label: 'Inquiries', description: 'Customer inquiries and their status.', superAdminOnly: false, ownerOrAbove: false },
      { key: 'reports', label: 'Reports', description: 'Inquiry demand and stock reports.', superAdminOnly: false, ownerOrAbove: false },
      { key: 'users', label: 'Users', description: 'Staff and investor accounts.', superAdminOnly: false, ownerOrAbove: true },
      { key: 'system_config', label: 'System Config', description: 'System settings that tune the shop.', superAdminOnly: true, ownerOrAbove: false },
      { key: 'roles', label: 'Roles', description: 'Which modules each role can open.', superAdminOnly: true, ownerOrAbove: false },
      { key: 'audit', label: 'Audit log', description: 'Who did what, and when.', superAdminOnly: false, ownerOrAbove: false },
    ],
    roles: [
      { name: 'SuperAdmin', locked: true, builtIn: true, permissions: ['dashboard', 'products', 'inquiries', 'reports', 'users', 'system_config', 'roles', 'audit'], userCount: 1 },
      { name: 'Owner', locked: false, builtIn: true, permissions: ['dashboard', 'products', 'inquiries', 'reports', 'users', 'audit'], userCount: 1 },
      { name: 'Staff', locked: false, builtIn: true, permissions: ['products', 'inquiries'], userCount: 3 },
      { name: 'Investor', locked: false, builtIn: true, permissions: ['dashboard', 'reports'], userCount: 1 },
    ],
  }
}

/** A custom role as the API lists it: no modules ticked unless given. */
export function customRole(name: string, overrides: Partial<RolesMatrix['roles'][number]> = {}): RolesMatrix['roles'][number] {
  return { name, locked: false, builtIn: false, permissions: [], userCount: 0, ...overrides }
}

export function sale(overrides: Partial<Sale> = {}): Sale {
  return {
    id: 's1',
    inquiryId: 'i1',
    source: 'Inquiry',
    customerName: 'Maria Santos',
    status: 'Completed',
    total: 1200,
    soldAt: '2026-03-02T09:00:00Z',
    soldBy: 'Test Staff',
    voidedAt: null,
    voidedBy: null,
    voidReason: null,
    lines: [
      { productId: 'p1', productName: 'Digital BP Monitor', quantity: 1, unitPrice: 1200, lineTotal: 1200, vatRemoved: 0, discountAmount: 0 },
    ],
    discountType: null,
    discountName: null,
    discountIdNumber: null,
    invoiceNumber: null,
    vatRemoved: 0,
    discountAmount: 0,
    paymentMethod: 'Cash',
    paymentReference: null,
    ...overrides,
  }
}

/** A walk-in sale with no name, as the Sales list returns it. */
export function saleSummary(overrides: Partial<SaleSummary> = {}): SaleSummary {
  return {
    id: 's1',
    source: 'WalkIn',
    status: 'Completed',
    customerName: null,
    inquiryId: null,
    total: 150,
    units: 3,
    soldAt: '2026-12-23T02:00:00Z',
    soldBy: 'Test Staff',
    discountType: null,
    paymentMethod: 'Cash',
    ...overrides,
  }
}

export function storeInfo(overrides: Partial<StoreInfo> = {}): StoreInfo {
  return { storeName: 'Medical Depot', storeAddress: '12 Rizal St., Cebu City', storeTin: '123-456-789-000', vatRegistered: true, ...overrides }
}

export function saleProductOption(overrides: Partial<SaleProductOption> = {}): SaleProductOption {
  return { id: 'p1', name: 'Paracetamol 500mg', sku: 'PCM-500', price: 4.5, available: 10, discountEligible: true, ...overrides }
}

/** A draft with two lines: one in stock, one asked for more than is on hand. */
export function saleDraft(overrides: Partial<SaleDraft> = {}): SaleDraft {
  return {
    items: [
      { inquiryItemId: 'ii1', productId: 'p1', productName: 'Digital BP Monitor', quantity: 1, unitPrice: 1200, onHand: 5, discountEligible: false },
      { inquiryItemId: 'ii2', productId: 'p2', productName: 'Amoxicillin 500mg', quantity: 2, unitPrice: 12.5, onHand: 1, discountEligible: true },
    ],
    ...overrides,
  }
}

export function inquiryNote(overrides: Partial<InquiryNote> = {}): InquiryNote {
  return { id: 'n1', text: 'Called, will decide on Friday.', createdAt: '2026-03-02T09:00:00Z', authorName: 'Test Staff', ...overrides }
}

/** An inquiry as the staff API returns it: open, no sale, no follow-up and no notes unless given. */
export function inquiry(overrides: Partial<Inquiry> = {}): Inquiry {
  return {
    id: 'i1',
    customerName: 'Maria Santos',
    phone: '0917 123 4567',
    email: 'maria@example.com',
    message: 'Is it available today?',
    status: 'New',
    createdAt: '2026-03-01T10:00:00Z',
    items: [{ productId: 'p1', productName: 'Digital BP Monitor', quantity: 1, isPrescriptionOnly: false }],
    sale: null,
    followUpOn: null,
    notes: [],
    ...overrides,
  }
}

/** An audit entry as the API returns it: a product edit by the Owner, no details beyond one change unless given. */
export function auditEntry(overrides: Partial<AuditEntry> = {}): AuditEntry {
  return {
    id: 'e1',
    at: '2026-12-18T02:30:00Z',
    actorId: 'u1',
    actorName: 'Test Owner',
    area: 'Products',
    action: 'product.updated',
    summary: 'Edited product Paracetamol 500mg Tablet',
    targetType: 'Product',
    targetId: '00000000-0000-4000-8000-0000000000a1',
    targetLabel: 'Paracetamol 500mg Tablet',
    changes: [],
    username: null,
    ipAddress: null,
    ...overrides,
  }
}

/** What the audit filters offer: two people and the eight areas, in the server's order. */
export function auditFilters(overrides: Partial<AuditFilters> = {}): AuditFilters {
  return {
    actors: [
      { id: 'u1', name: 'Test Owner', roles: ['Owner'] },
      { id: 'u2', name: 'Sam Santos', roles: ['Staff'] },
    ],
    roles: ['Owner', 'Staff'],
    areas: ['Sales', 'Stock', 'Products', 'Users', 'Roles', 'Settings', 'Inquiries', 'SignIn'],
    ...overrides,
  }
}

export function supplier(overrides: Partial<Supplier> = {}): Supplier {
  return {
    id: 's1',
    name: 'Acme Medical Supply',
    contactPerson: 'Ana Cruz',
    phone: '0917 000 0000',
    email: 'orders@acme.example',
    notes: null,
    isActive: true,
    ...overrides,
  }
}

export function productOption(overrides: Partial<ProductOption> = {}): ProductOption {
  return { id: 'p1', name: 'Paracetamol 500mg', sku: 'PCM-500', costPrice: 2.5, tracksExpiry: true, ...overrides }
}

export function orderSummary(overrides: Partial<OrderSummary> = {}): OrderSummary {
  return {
    id: 'o1',
    number: 'PO-0001',
    supplierName: 'Acme Medical Supply',
    status: 'Draft',
    closedShort: false,
    expectedOn: null,
    total: 25,
    orderedUnits: 10,
    receivedUnits: 0,
    createdAt: '2026-12-20T02:00:00Z',
    ...overrides,
  }
}

export function purchaseOrder(overrides: Partial<Order> = {}): Order {
  return {
    id: 'o1',
    number: 'PO-0001',
    supplierId: 's1',
    supplierName: 'Acme Medical Supply',
    status: 'Draft',
    closedShort: false,
    expectedOn: null,
    notes: null,
    total: 25,
    createdBy: 'Test Staff',
    createdAt: '2026-12-20T02:00:00Z',
    orderedAt: null,
    lines: [
      { id: 'l1', productId: 'p1', productName: 'Paracetamol 500mg', sku: 'PCM-500', tracksExpiry: true, quantity: 10, unitCost: 2.5, receivedQuantity: 0 },
    ],
    receipts: [],
    ...overrides,
  }
}
