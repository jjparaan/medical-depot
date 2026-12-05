import type { AdminProduct, CatalogCategory, CatalogProduct, Category, Paged } from '../api/types'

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
    createdAt: '2026-01-01T00:00:00Z',
    updatedAt: '2026-01-01T00:00:00Z',
    ...overrides,
  }
}
