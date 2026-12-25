import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { PermissionKey } from '@/features/auth'
import { formatDateTime } from '@/shared/lib/format'
import { signedIn } from '@/shared/test/auth'
import { sale } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'
import type { Sale } from './types'

const GET_ONE = 'GET /api/admin/sales/s1'
const VOID = 'POST /api/admin/sales/s1/void'
const CUSTOMERS = 'GET /api/admin/inquiries/customers'
const URL = '/admin/sales/s1'

const walkIn = (overrides: Partial<Sale> = {}) =>
  sale({
    inquiryId: null,
    source: 'WalkIn',
    customerName: null,
    total: 1250,
    lines: [
      { productId: 'p1', productName: 'Digital BP Monitor', quantity: 1, unitPrice: 1200, lineTotal: 1200, vatRemoved: 0, discountAmount: 0 },
      { productId: 'p2', productName: 'Cotton Balls', quantity: 2, unitPrice: 25, lineTotal: 50, vatRemoved: 0, discountAmount: 0 },
    ],
    ...overrides,
  })

const summary = () => screen.getByRole('region', { name: 'Sale summary' })

describe('SalePage', () => {
  it('shows the lines, total, source, customer, who and when', async () => {
    mockApi({ ...signedIn('Staff'), [GET_ONE]: () => walkIn() })

    renderApp(URL)

    const lines = await screen.findByRole('table', { name: 'Products sold' })
    const row = within(lines).getByRole('row', { name: /Cotton Balls/ })
    expect(row).toHaveTextContent('₱25.00')
    expect(row).toHaveTextContent('₱50.00')
    expect(summary()).toHaveTextContent('Walk-in customer')
    expect(within(summary()).getByText('Walk-in')).toBeInTheDocument()
    expect(summary()).toHaveTextContent('₱1,250.00')
    expect(summary()).toHaveTextContent('Test Staff')
    expect(summary()).toHaveTextContent(formatDateTime('2026-03-02T09:00:00Z'))
    expect(screen.getByRole('link', { name: 'New sale' })).toHaveAttribute('href', '/admin/sales/new')
    expect(screen.getByRole('link', { name: 'Back to sales' })).toHaveAttribute('href', '/admin/sales')
    expect(screen.queryByRole('link', { name: 'View inquiry' })).not.toBeInTheDocument()
    // Staff do not hold the Sales module.
    expect(screen.queryByRole('button', { name: 'Void sale' })).not.toBeInTheDocument()
  })

  it('sorts the lines by a column', async () => {
    const user = userEvent.setup()
    mockApi({ ...signedIn('Staff'), [GET_ONE]: () => walkIn() })
    renderApp(URL)
    const lines = await screen.findByRole('table', { name: 'Products sold' })
    expect(within(lines).getAllByRole('rowheader')[0]).toHaveTextContent('Digital BP Monitor')

    await user.click(within(lines).getByRole('button', { name: 'Product' }))

    expect(within(lines).getAllByRole('rowheader')[0]).toHaveTextContent('Cotton Balls')
  })

  it("links to the inquiry of an inquiry sale: the customer's inquiries, whatever their status", async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...signedIn('Staff'),
      [GET_ONE]: () => sale(),
      [CUSTOMERS]: () => ({ items: [], total: 0, page: 1, pageSize: 20 }),
      'GET /api/admin/inquiries/follow-up-count': () => ({ due: 0 }),
    })
    renderApp(URL)

    await user.click(await screen.findByRole('link', { name: 'View inquiry' }))

    expect(await screen.findByRole('searchbox')).toHaveValue('Maria Santos')
    expect(screen.getByRole('button', { name: 'All' })).toHaveAttribute('aria-pressed', 'true')
    const { searchParams } = api.callsTo(CUSTOMERS)[0].url
    expect(searchParams.get('search')).toBe('Maria Santos')
    expect(searchParams.has('status')).toBe(false)
  })

  it('does not link to the inquiry for someone who cannot open inquiries', async () => {
    const permissions: PermissionKey[] = ['record_sales']
    mockApi({ ...signedIn('Staff', 'Test Staff', permissions), [GET_ONE]: () => sale() })

    renderApp(URL)

    await screen.findByRole('table', { name: 'Products sold' })
    expect(screen.queryByRole('link', { name: 'View inquiry' })).not.toBeInTheDocument()
  })

  it('voids a sale with a reason, shows it as voided and moves focus to the heading', async () => {
    const user = userEvent.setup()
    let current = walkIn()
    const api = mockApi({
      ...signedIn('Owner'),
      [GET_ONE]: () => current,
      [VOID]: () => (current = walkIn({ status: 'Voided', voidedAt: '2026-03-02T10:00:00Z', voidedBy: 'Test Owner', voidReason: 'Wrong item' })),
    })
    renderApp(URL)

    await user.click(await screen.findByRole('button', { name: 'Void sale' }))
    const dialog = await screen.findByRole('dialog')
    await user.type(within(dialog).getByLabelText('Reason'), 'Wrong item')
    await user.click(within(dialog).getByRole('button', { name: 'Void sale' }))

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(api.callsTo(VOID)[0].body).toEqual({ reason: 'Wrong item' })
    expect(await within(summary()).findByText('Wrong item')).toBeInTheDocument()
    expect(summary()).toHaveTextContent('Test Owner')
    expect(screen.getByText('Voided')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Void sale' })).not.toBeInTheDocument()
    expect(screen.getByRole('heading', { level: 1 })).toHaveFocus()
  })

  it('returns focus to Void sale when the dialog is cancelled', async () => {
    const user = userEvent.setup()
    mockApi({ ...signedIn('Owner'), [GET_ONE]: () => walkIn() })
    renderApp(URL)
    await user.click(await screen.findByRole('button', { name: 'Void sale' }))

    await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Cancel' }))

    expect(screen.getByRole('button', { name: 'Void sale' })).toHaveFocus()
  })

  it.each([
    ['Owner', 404, 'This sale does not exist.'],
    ['Staff', 404, "This sale does not exist, or it is not one of today's sales."],
    ['Staff', 500, 'Could not load the sale. Please try again.'],
  ])('tells %s why the sale is not shown (%i)', async (role, status, message) => {
    mockApi({ ...signedIn(role), [GET_ONE]: () => jsonResponse(status, {}) })

    renderApp(URL)

    expect(await screen.findByRole('alert')).toHaveTextContent(message)
    expect(screen.getByRole('link', { name: 'Back to sales' })).toBeInTheDocument()
  })
})

describe('SalePage, discounted sale', () => {
  it('shows the discount on the line and the claim in the summary, with a slip to print', async () => {
    mockApi({
      ...signedIn('Staff'),
      [GET_ONE]: () =>
        walkIn({
          total: 80,
          lines: [
            { productId: 'p1', productName: 'Paracetamol', quantity: 1, unitPrice: 112, lineTotal: 80, vatRemoved: 12, discountAmount: 20 },
          ],
          discountType: 'Pwd',
          discountName: 'Ana Cruz',
          discountIdNumber: 'PWD-1',
          invoiceNumber: 'INV-7',
          vatRemoved: 12,
          discountAmount: 20,
        }),
    })

    renderApp(URL)

    const lines = await screen.findByRole('table', { name: 'Products sold' })
    expect(within(lines).getByRole('row', { name: /Paracetamol/ })).toHaveTextContent('VAT removed ₱12.00 · Discount ₱20.00')
    expect(summary()).toHaveTextContent('Gross₱112.00')
    expect(summary()).toHaveTextContent('PWD discountAna Cruz')
    expect(summary()).toHaveTextContent('ID numberPWD-1')
    expect(summary()).toHaveTextContent('BIR invoice no.INV-7')
    expect(screen.getByRole('button', { name: 'Print slip' })).toBeInTheDocument()
  })
})

describe('SalePage, payment', () => {
  it('shows how it was paid with the reference', async () => {
    mockApi({ ...signedIn('Owner'), [GET_ONE]: () => walkIn({ paymentMethod: 'GCash', paymentReference: '123' }) })

    renderApp(URL)

    await screen.findByRole('table', { name: 'Products sold' })
    expect(summary()).toHaveTextContent('Paid byGCashReference no. 123')
    expect(within(summary()).getByRole('button', { name: 'Change payment' })).toBeInTheDocument()
  })

  it('says when it was not recorded, and shows no reference', async () => {
    mockApi({ ...signedIn('Owner'), [GET_ONE]: () => walkIn({ paymentMethod: null }) })

    renderApp(URL)

    await screen.findByRole('table', { name: 'Products sold' })
    expect(summary()).toHaveTextContent('Paid byNot recorded')
    expect(summary()).not.toHaveTextContent('Reference no.')
  })

  it.each([
    ['Staff', 'Completed'],
    ['Owner', 'Voided'],
  ] as const)('does not offer Change payment to %s on a %s sale', async (role, status) => {
    mockApi({ ...signedIn(role), [GET_ONE]: () => walkIn({ status }) })

    renderApp(URL)

    await screen.findByRole('table', { name: 'Products sold' })
    expect(screen.queryByRole('button', { name: 'Change payment' })).not.toBeInTheDocument()
  })
})
