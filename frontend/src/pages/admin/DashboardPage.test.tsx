import { screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import type { DashboardSummary } from '../../api/types'
import { signedIn } from '@/shared/test/auth'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'

const SUMMARY = 'GET /api/admin/dashboard/summary'

const summary = (overrides: Partial<DashboardSummary> = {}): DashboardSummary => ({
  totalProducts: 12,
  publishedProducts: 11,
  unitsOnHand: 15,
  inventoryCostValue: 200,
  inventoryRetailValue: 300,
  lowStockCount: 2,
  outOfStockCount: 1,
  openInquiries: 4,
  lowStock: [
    { productId: 'pc', sku: 'C', name: 'Product C', stockOnHand: 0, reorderLevel: 2 },
    { productId: 'pb', sku: 'B', name: 'Product B', stockOnHand: 5, reorderLevel: 5 },
  ],
  ...overrides,
})

const stat = (label: string) => within(screen.getByRole('region', { name: label }))

describe('DashboardPage', () => {
  it('shows the key figures', async () => {
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => summary() })

    renderApp('/admin/dashboard')

    expect(await screen.findByRole('region', { name: 'Units on hand' })).toBeInTheDocument()
    expect(stat('Products').getByText('12')).toBeInTheDocument()
    expect(stat('Products').getByText('11 published')).toBeInTheDocument()
    expect(stat('Units on hand').getByText('15')).toBeInTheDocument()
    expect(stat('Inventory value (cost)').getByText(/200\.00/)).toBeInTheDocument()
    expect(stat('Inventory value (retail)').getByText(/300\.00/)).toBeInTheDocument()
    expect(stat('Low stock').getByText('2')).toBeInTheDocument()
    expect(stat('Out of stock').getByText('1')).toBeInTheDocument()
    expect(stat('Open inquiries').getByText('4')).toBeInTheDocument()
  })

  it('lists low stock items and links them to the product page for the owner', async () => {
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => summary() })

    renderApp('/admin/dashboard')

    const list = await screen.findByRole('list', { name: 'Low stock items' })
    expect(within(list).getByRole('link', { name: 'Product C' })).toHaveAttribute('href', '/admin/products/pc')
    expect(within(list).getByText(/0 on hand/)).toBeInTheDocument()
    expect(within(list).getByText(/reorder at 5/)).toBeInTheDocument()
  })

  it('shows investors the same figures without product links', async () => {
    mockApi({ ...signedIn('Investor'), [SUMMARY]: () => summary() })

    renderApp('/admin/dashboard')

    const list = await screen.findByRole('list', { name: 'Low stock items' })
    expect(within(list).getByText('Product C')).toBeInTheDocument()
    expect(within(list).queryByRole('link')).not.toBeInTheDocument()
  })

  it('says when nothing needs restocking', async () => {
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => summary({ lowStockCount: 0, lowStock: [] }) })

    renderApp('/admin/dashboard')

    expect(await screen.findByText('Nothing needs restocking.')).toBeInTheDocument()
  })

  it('shows an error when the summary cannot be loaded', async () => {
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => jsonResponse(500, {}) })

    renderApp('/admin/dashboard')

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load the dashboard')
  })

  it('is closed to staff', async () => {
    mockApi({ ...signedIn('Staff') })

    renderApp('/admin/dashboard')

    expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeInTheDocument()
  })
})
