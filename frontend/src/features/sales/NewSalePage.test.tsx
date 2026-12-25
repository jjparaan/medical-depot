import { onlineManager } from '@tanstack/react-query'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it } from 'vitest'
import { signedIn } from '@/shared/test/auth'
import { sale, saleProductOption, storeInfo } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import type { MockRequest } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'
import type { RecordWalkInSale, Sale } from './types'

const OPTIONS = 'GET /api/admin/sales/product-options'
const CREATE = 'POST /api/admin/sales'
const LIST = 'GET /api/admin/sales'
const NEW = '/admin/sales/new'
const STORE = 'GET /api/admin/sales/store-info'
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/

const gauze = saleProductOption({ id: 'p2', name: 'Gauze Pad', sku: 'GZ-1', price: 12, available: 2, discountEligible: false })

/** The sale the server would record for what was sent. */
const recorded = (request: RecordWalkInSale, overrides: Partial<Sale> = {}): Sale =>
  sale({
    id: 's9',
    inquiryId: null,
    source: request.source,
    customerName: request.customerName,
    total: request.lines.reduce((sum, line) => sum + line.quantity * line.unitPrice, 0),
    lines: request.lines.map((line) => ({
      ...line,
      productName: `Product ${line.productId}`,
      lineTotal: line.quantity * line.unitPrice,
      vatRemoved: 0,
      discountAmount: 0,
    })),
    discountType: request.discount?.type ?? null,
    discountName: request.discount?.name ?? null,
    discountIdNumber: request.discount?.idNumber ?? null,
    invoiceNumber: request.invoiceNumber ?? null,
    paymentMethod: request.paymentMethod,
    paymentReference: request.paymentReference ?? null,
    ...overrides,
  })

const routes = () => ({
  ...signedIn('Staff'),
  [OPTIONS]: () => [saleProductOption(), gauze],
  [STORE]: () => storeInfo(),
  [CREATE]: ({ body }: MockRequest) => jsonResponse(201, recorded(body as RecordWalkInSale)),
  'GET /api/admin/sales/s9': () => recorded({ id: 's9', source: 'WalkIn', customerName: null, lines: [{ productId: 'p2', quantity: 1, unitPrice: 12 }], paymentMethod: 'Cash' }),
})

type Typist = ReturnType<typeof userEvent.setup>

async function addProduct(user: Typist, name: RegExp) {
  await user.type(await screen.findByLabelText('Add a product'), 'a')
  const results = await screen.findByRole('list', { name: 'Matching products' })
  await user.click(within(results).getByRole('button', { name }))
}
const line = (name: string) => screen.getByRole('group', { name: new RegExp(name) })
const press = (user: Typist) => user.click(screen.getByRole('button', { name: 'Record sale' }))
const method = (name: string) => screen.getByRole('radio', { name })
/** Says it was paid in cash, then records. */
async function record(user: Typist) {
  await user.click(method('Cash'))
  await press(user)
}
async function retype(user: Typist, input: HTMLElement, value: string) {
  await user.clear(input)
  if (value) await user.type(input, value)
}

afterEach(() => onlineManager.setOnline(true))

describe('NewSalePage', () => {
  it('adds products with their price, totals them, and warns above the available stock', async () => {
    const user = userEvent.setup()
    mockApi(routes())
    renderApp(NEW)
    expect(await screen.findByLabelText('Source')).toHaveValue('WalkIn')

    await addProduct(user, /Paracetamol/)
    await addProduct(user, /Gauze/)

    expect(within(line('Gauze')).getByLabelText('Unit price')).toHaveValue('12.00')
    expect(within(line('Gauze')).getByLabelText('Quantity')).toHaveValue('1')
    await retype(user, within(line('Gauze')).getByLabelText('Quantity'), '3')
    expect(within(line('Gauze')).getByLabelText('Quantity')).toHaveAccessibleDescription('Only 2 available.')
    expect(line('Gauze')).toHaveTextContent('Line total ₱36.00')
    expect(screen.getByText('Total ₱40.50')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Remove Paracetamol 500mg' }))
    expect(screen.getByText('Total ₱36.00')).toBeInTheDocument()
    expect(line('Gauze')).toHaveFocus()
    await user.click(screen.getByRole('button', { name: 'Remove Gauze Pad' }))
    expect(screen.getByLabelText('Add a product')).toHaveFocus()
  })

  it('shows the price and available stock of a match and will not add a product twice', async () => {
    const user = userEvent.setup()
    mockApi(routes())
    renderApp(NEW)
    await addProduct(user, /Gauze/)

    await user.type(screen.getByLabelText('Add a product'), 'a')
    const results = await screen.findByRole('list', { name: 'Matching products' })

    expect(within(results).getByRole('button', { name: /Paracetamol/ })).toHaveTextContent('PCM-500 · ₱4.50 · 10 available')
    expect(within(results).getByRole('button', { name: /Gauze/ })).toBeDisabled()
    expect(within(results).getByRole('button', { name: /Gauze/ })).toHaveTextContent('Already on the sale')
  })

  it('records the sale, says so and opens it', async () => {
    const user = userEvent.setup()
    const api = mockApi(routes())
    renderApp(NEW)
    await addProduct(user, /Gauze/)
    await user.selectOptions(screen.getByLabelText('Source'), 'Phone')
    await user.type(screen.getByLabelText('Customer name (optional)'), ' Ana Cruz ')
    await retype(user, within(line('Gauze')).getByLabelText('Unit price'), '10.50')

    await record(user)

    expect(await screen.findByText('Sale recorded.')).toBeInTheDocument()
    expect(api.callsTo(CREATE)[0].body).toEqual({
      id: expect.stringMatching(GUID),
      source: 'Phone',
      customerName: 'Ana Cruz',
      lines: [{ productId: 'p2', quantity: 1, unitPrice: 10.5 }],
      paymentMethod: 'Cash',
    })
    expect(await screen.findByRole('table', { name: 'Products sold' })).toBeInTheDocument()
  })

  it('checks the form before sending it and goes to the first problem', async () => {
    const user = userEvent.setup()
    const api = mockApi(routes())
    renderApp(NEW)
    await screen.findByLabelText('Add a product')

    await record(user)

    expect(screen.getByLabelText('Add a product')).toHaveAccessibleDescription('Add at least one product.')
    expect(screen.getByLabelText('Add a product')).toHaveFocus()

    await addProduct(user, /Gauze/)
    expect(screen.queryByText('Add at least one product.')).not.toBeInTheDocument()
    const quantity = within(line('Gauze')).getByLabelText('Quantity')
    await retype(user, quantity, '0')
    await retype(user, within(line('Gauze')).getByLabelText('Unit price'), '1.234')
    await record(user)

    expect(quantity).toHaveAccessibleDescription('Enter a whole number from 1 to 999.')
    expect(quantity).toHaveFocus()
    expect(within(line('Gauze')).getByLabelText('Unit price')).toHaveAccessibleDescription('Enter a price of 0 or more with at most 2 decimals.')
    expect(api.callsTo(CREATE)).toHaveLength(0)

    await retype(user, quantity, '2')
    expect(quantity).not.toHaveAttribute('aria-invalid')
  })

  it('puts server errors on their fields and lines, also after a line is removed', async () => {
    const user = userEvent.setup()
    mockApi({
      ...routes(),
      [CREATE]: () =>
        jsonResponse(400, {
          title: 'One or more validation errors occurred.',
          errors: {
            customerName: ['Name must be 120 characters or fewer.'],
            'lines[1].productId': ['Product not found.'],
            'lines[1].unitPrice': ['Unit price is too high.'],
          },
        }),
    })
    renderApp(NEW)
    await addProduct(user, /Paracetamol/)
    await addProduct(user, /Gauze/)

    await record(user)

    expect(await within(line('Gauze')).findByText('Product not found.')).toBeInTheDocument()
    expect(screen.getByLabelText('Customer name (optional)')).toHaveAccessibleDescription('Name must be 120 characters or fewer.')
    expect(screen.getByLabelText('Customer name (optional)')).toHaveFocus()
    await user.click(screen.getByRole('button', { name: 'Remove Paracetamol 500mg' }))
    expect(within(line('Gauze')).getByLabelText('Unit price')).toHaveAccessibleDescription('Unit price is too high.')
  })

  it.each([
    'Not enough stock for Gauze Pad. On hand: 2.',
    'This sale was already recorded and nothing was changed. Ask someone who can see all sales to check it.',
  ])('shows the sentence of a conflict: %s', async (title) => {
    const user = userEvent.setup()
    mockApi({ ...routes(), [CREATE]: () => jsonResponse(409, { title }) })
    renderApp(NEW)
    await addProduct(user, /Gauze/)

    await record(user)

    expect(await screen.findByRole('alert')).toHaveTextContent(title)
    expect(screen.queryByText('Sale recorded.')).not.toBeInTheDocument()
  })

  it('sends the same id again after a network error, and a new one for the next sale', async () => {
    const user = userEvent.setup()
    let fail = true
    const api = mockApi({
      ...routes(),
      [CREATE]: ({ body }) => {
        if (fail) throw new TypeError('Failed to fetch')
        return recorded(body as RecordWalkInSale)
      },
    })
    renderApp(NEW)
    await addProduct(user, /Gauze/)
    await record(user)
    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Could not confirm that the sale was recorded. Press Record sale again: it will not be recorded twice.',
    )

    fail = false
    await record(user)
    expect(await screen.findByText('Sale recorded.')).toBeInTheDocument()

    await user.click(await screen.findByRole('link', { name: 'New sale' }))
    await addProduct(user, /Gauze/)
    await record(user)
    await waitFor(() => expect(api.callsTo(CREATE)).toHaveLength(3))
    const ids = api.callsTo(CREATE).map((call) => (call.body as RecordWalkInSale).id)
    expect(ids[1]).toBe(ids[0])
    expect(ids[2]).not.toBe(ids[0])
  })

  it('fails at once when offline instead of waiting to send the sale later', async () => {
    const user = userEvent.setup()
    let offline = true
    const api = mockApi({
      ...routes(),
      [CREATE]: ({ body }) => {
        if (offline) throw new TypeError('Failed to fetch')
        return recorded(body as RecordWalkInSale)
      },
    })
    renderApp(NEW)
    await addProduct(user, /Gauze/)
    onlineManager.setOnline(false)

    await record(user)

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not confirm that the sale was recorded.')
    expect(api.callsTo(CREATE)).toHaveLength(1)

    offline = false
    onlineManager.setOnline(true)
    expect(api.callsTo(CREATE)).toHaveLength(1)
    await record(user)
    expect(await screen.findByText('Sale recorded.')).toBeInTheDocument()
    expect(api.callsTo(CREATE)).toHaveLength(2)
  })

  it('cannot be changed while it is being recorded', async () => {
    const user = userEvent.setup()
    let answer: (response: Response) => void = () => {}
    mockApi({ ...routes(), [CREATE]: () => new Promise<Response>((resolve) => (answer = resolve)) })
    renderApp(NEW)
    await addProduct(user, /Gauze/)

    await record(user)

    const quantity = within(line('Gauze')).getByLabelText('Quantity')
    expect(quantity).toHaveAttribute('readonly')
    expect(within(line('Gauze')).getByLabelText('Unit price')).toHaveAttribute('readonly')
    expect(screen.getByLabelText('Customer name (optional)')).toHaveAttribute('readonly')
    expect(screen.getByLabelText('Add a product')).toHaveAttribute('readonly')
    expect(screen.getByLabelText('Source')).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Remove Gauze Pad' })).toBeDisabled()

    answer(jsonResponse(409, { title: 'Not enough stock for Gauze Pad. On hand: 0.' }))
    await screen.findByRole('alert')
    await waitFor(() => expect(quantity).not.toHaveAttribute('readonly'))
    expect(screen.getByLabelText('Source')).toBeEnabled()
  })

  it.each([
    [409, { title: 'Not enough stock for Gauze Pad. On hand: 0.' }, 'New sale: Not enough stock for Gauze Pad. On hand: 0.'],
    [400, { errors: { 'lines[0].productId': ['Product not found.'] } }, 'The sale was not recorded: Product not found.'],
    [500, {}, 'Could not confirm that the sale was recorded. Look for it on the Sales page before you enter it again.'],
  ])('says so in a toast when it fails (%i) after the form was left', async (status, body, message) => {
    const user = userEvent.setup()
    let answer: (response: Response) => void = () => {}
    mockApi({
      ...routes(),
      [CREATE]: () => new Promise<Response>((resolve) => (answer = resolve)),
      [LIST]: () => ({ items: [], total: 0, page: 1, pageSize: 20 }),
    })
    renderApp(NEW)
    await addProduct(user, /Gauze/)
    await record(user)
    await user.click(screen.getByRole('link', { name: 'Cancel' }))
    await screen.findByText('No sales found.')

    answer(jsonResponse(status, body))

    expect(await screen.findByText(message)).toBeInTheDocument()
  })

  it('does not say recorded when a resend finds the sale voided', async () => {
    const user = userEvent.setup()
    mockApi({ ...routes(), [CREATE]: ({ body }) => recorded(body as RecordWalkInSale, { status: 'Voided' }) })
    renderApp(NEW)
    await addProduct(user, /Gauze/)

    await record(user)

    expect(await screen.findByText('This sale was already recorded and has since been voided.')).toBeInTheDocument()
    expect(await screen.findByRole('table', { name: 'Products sold' })).toBeInTheDocument()
    expect(screen.queryByText('Sale recorded.')).not.toBeInTheDocument()
  })

  it('warns when a resend finds the sale recorded before the last changes', async () => {
    const user = userEvent.setup()
    let first: RecordWalkInSale | null = null
    mockApi({
      ...routes(),
      [CREATE]: ({ body }) => {
        if (first) return recorded(first)
        first = body as RecordWalkInSale
        throw new TypeError('Failed to fetch')
      },
    })
    renderApp(NEW)
    await addProduct(user, /Gauze/)
    await record(user)
    await screen.findByRole('alert')
    await retype(user, within(line('Gauze')).getByLabelText('Quantity'), '2')

    await record(user)

    expect(
      await screen.findByText('This sale was already recorded before your last changes. The changes were not saved.'),
    ).toBeInTheDocument()
    expect(screen.queryByText('Sale recorded.')).not.toBeInTheDocument()
  })

  it('cannot be sent twice while it is being recorded, and does not pull back someone who left', async () => {
    const user = userEvent.setup()
    let answer: () => void = () => {}
    mockApi({
      ...routes(),
      [CREATE]: ({ body }) =>
        new Promise<Response>((resolve) => (answer = () => resolve(jsonResponse(201, recorded(body as RecordWalkInSale))))),
      [LIST]: () => ({ items: [], total: 0, page: 1, pageSize: 20 }),
    })
    renderApp(NEW)
    await addProduct(user, /Gauze/)
    await record(user)
    expect(screen.getByRole('button', { name: 'Record sale' })).toBeDisabled()
    await user.click(screen.getByRole('link', { name: 'Cancel' }))
    await screen.findByText('No sales found.')

    answer()

    expect(await screen.findByText('Sale recorded.')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Sales' })).toBeInTheDocument()
  })
})

const medicine = saleProductOption({ price: 112 })
const discountRoutes = () => ({ ...routes(), [OPTIONS]: () => [medicine, gauze] })
const discountSelect = () => screen.getByLabelText('Discount')
const MARKED_DOWN = 'This price is already marked down. Give the larger of the two discounts, not both.'

async function chooseSenior(user: Typist) {
  await waitFor(() => expect(discountSelect()).toBeEnabled())
  await user.selectOptions(discountSelect(), 'Senior')
}

describe('NewSalePage, senior/PWD discount', () => {
  it('cannot be chosen until the store has answered whether it is VAT-registered', async () => {
    mockApi({ ...routes(), [STORE]: () => storeInfo({ vatRegistered: null }) })
    renderApp(NEW)

    expect(await screen.findByText('Set whether the store is VAT-registered in System Config first.')).toBeInTheDocument()
    expect(discountSelect()).toBeDisabled()
    expect(discountSelect()).toHaveValue('')
    expect(screen.queryByLabelText('ID number')).not.toBeInTheDocument()
  })

  it('shows the sum per line and for the sale, prefills the name and warns about a marked-down price', async () => {
    const user = userEvent.setup()
    mockApi(discountRoutes())
    renderApp(NEW)
    await addProduct(user, /Paracetamol/)
    await addProduct(user, /Gauze/)
    await user.type(screen.getByLabelText('Customer name (optional)'), 'Lola Cruz')
    expect(screen.queryByText('No discount')).not.toBeInTheDocument()

    await chooseSenior(user)

    expect(screen.getByLabelText('Name on ID')).toHaveValue('Lola Cruz')
    expect(line('Paracetamol')).toHaveTextContent('VAT removed ₱12.00 · Discount ₱20.00 · Amount ₱80.00')
    expect(line('Gauze')).toHaveTextContent('No discount')
    const totals = screen.getByLabelText('Sale total')
    expect(totals).toHaveTextContent('Gross₱124.00')
    expect(totals).toHaveTextContent('VAT removed₱12.00')
    expect(totals).toHaveTextContent('Discount₱20.00')
    expect(totals).toHaveTextContent('To pay₱92.00')

    expect(screen.queryByText(MARKED_DOWN)).not.toBeInTheDocument()
    await retype(user, within(line('Paracetamol')).getByLabelText('Unit price'), '100')
    expect(within(line('Paracetamol')).getByText(MARKED_DOWN)).toBeInTheDocument()
    await retype(user, within(line('Gauze')).getByLabelText('Unit price'), '1')
    expect(within(line('Gauze')).queryByText(MARKED_DOWN)).not.toBeInTheDocument()
  })

  it('asks for the name and ID number, then sends them with the invoice number', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...discountRoutes(),
      [CREATE]: ({ body }: MockRequest) => jsonResponse(201, recorded(body as RecordWalkInSale, { total: 80 })),
    })
    renderApp(NEW)
    await addProduct(user, /Paracetamol/)
    await chooseSenior(user)

    await record(user)

    expect(screen.getByLabelText('Name on ID')).toHaveAccessibleDescription('Enter the name on the ID.')
    expect(screen.getByLabelText('ID number')).toHaveAccessibleDescription('Enter the ID number.')
    expect(api.callsTo(CREATE)).toHaveLength(0)

    await user.type(screen.getByLabelText('Name on ID'), ' Ana Cruz ')
    await user.type(screen.getByLabelText('ID number'), ' SC-1 ')
    await user.type(screen.getByLabelText('BIR invoice no. (optional)'), ' INV-7 ')
    await record(user)

    expect(await screen.findByText('Sale recorded.')).toBeInTheDocument()
    expect(api.callsTo(CREATE)[0].body).toMatchObject({
      discount: { type: 'Senior', name: 'Ana Cruz', idNumber: 'SC-1' },
      invoiceNumber: 'INV-7',
    })
  })

  it('warns when the sale was recorded at another amount than the one previewed', async () => {
    const user = userEvent.setup()
    mockApi({
      ...discountRoutes(),
      // The store stopped being VAT-registered after the form read it.
      [CREATE]: ({ body }: MockRequest) => recorded(body as RecordWalkInSale, { total: 89.6 }),
    })
    renderApp(NEW)
    await addProduct(user, /Paracetamol/)
    await chooseSenior(user)
    await user.type(screen.getByLabelText('Name on ID'), 'Ana')
    await user.type(screen.getByLabelText('ID number'), 'SC-1')

    await record(user)

    expect(
      await screen.findByText('Sale recorded, but the amount to pay is ₱89.60, not ₱80.00: the discount settings changed.'),
    ).toBeInTheDocument()
    expect(screen.queryByText('Sale recorded.')).not.toBeInTheDocument()
  })

  it('stops previewing a discount once the server says none of the products gets it', async () => {
    const user = userEvent.setup()
    mockApi({
      ...discountRoutes(),
      [CREATE]: () =>
        jsonResponse(400, { errors: { 'discount.type': ['None of these products gets the discount.'] } }),
    })
    renderApp(NEW)
    await addProduct(user, /Paracetamol/)
    await chooseSenior(user)
    await user.type(screen.getByLabelText('Name on ID'), 'Ana')
    await user.type(screen.getByLabelText('ID number'), 'SC-1')

    await record(user)

    await waitFor(() => expect(line('Paracetamol')).toHaveTextContent('No discount'))
    expect(screen.getByLabelText('Sale total')).toHaveTextContent('To pay₱112.00')
    expect(discountSelect()).toHaveAccessibleDescription('None of these products gets the discount.')

    await addProduct(user, /Gauze/)
    expect(discountSelect()).not.toHaveAccessibleDescription('None of these products gets the discount.')
  })

  it('takes the missing-name message away once the customer name fills the field', async () => {
    const user = userEvent.setup()
    mockApi(discountRoutes())
    renderApp(NEW)
    await addProduct(user, /Paracetamol/)
    await chooseSenior(user)
    await record(user)
    expect(screen.getByLabelText('Name on ID')).toHaveAccessibleDescription('Enter the name on the ID.')

    await user.type(screen.getByLabelText('Customer name (optional)'), 'Lola')

    expect(screen.getByLabelText('Name on ID')).toHaveValue('Lola')
    expect(screen.getByLabelText('Name on ID')).not.toHaveAttribute('aria-invalid')
  })

  it('shows the server errors on the discount fields', async () => {
    const user = userEvent.setup()
    mockApi({
      ...discountRoutes(),
      [CREATE]: () =>
        jsonResponse(400, {
          title: 'One or more validation errors occurred.',
          errors: {
            'discount.type': ['None of these products gets the discount.'],
            'discount.idNumber': ['ID number must be 40 characters or fewer.'],
            invoiceNumber: ['BIR invoice no. must be 40 characters or fewer.'],
          },
        }),
    })
    renderApp(NEW)
    await addProduct(user, /Paracetamol/)
    await chooseSenior(user)
    await user.type(screen.getByLabelText('Name on ID'), 'Ana')
    await user.type(screen.getByLabelText('ID number'), '1')

    await record(user)

    await waitFor(() => expect(discountSelect()).toHaveAccessibleDescription('None of these products gets the discount.'))
    expect(screen.getByLabelText('ID number')).toHaveAccessibleDescription('ID number must be 40 characters or fewer.')
    expect(screen.getByLabelText('BIR invoice no. (optional)')).toHaveAccessibleDescription(
      'BIR invoice no. must be 40 characters or fewer.',
    )
  })

  it.each([
    ['the same claim', 'SC-1', 'Sale recorded.'],
    ['another ID number', 'SC-0', 'This sale was already recorded before your last changes. The changes were not saved.'],
  ])('tells a resend of a discounted sale with %s from a changed one', async (_name, stored, message) => {
    const user = userEvent.setup()
    mockApi({
      ...discountRoutes(),
      [CREATE]: ({ body }: MockRequest) =>
        recorded(body as RecordWalkInSale, { discountIdNumber: stored, total: 80 }),
    })
    renderApp(NEW)
    await addProduct(user, /Paracetamol/)
    await chooseSenior(user)
    await user.type(screen.getByLabelText('Name on ID'), 'Ana')
    await user.type(screen.getByLabelText('ID number'), 'SC-1')

    await record(user)

    expect(await screen.findByText(message)).toBeInTheDocument()
  })
})

describe('NewSalePage, payment', () => {
  it('preselects nothing, and asks how it was paid before sending', async () => {
    const user = userEvent.setup()
    const api = mockApi(routes())
    renderApp(NEW)
    await addProduct(user, /Gauze/)
    for (const radio of within(screen.getByRole('group', { name: 'Paid by' })).getAllByRole('radio')) expect(radio).not.toBeChecked()
    expect(screen.getByRole('button', { name: 'Record sale' })).toBeEnabled()

    await press(user)

    expect(method('Cash')).toHaveAccessibleDescription('Choose how it was paid.')
    expect(method('Cash')).toHaveAttribute('aria-invalid', 'true')
    expect(method('Cash')).toHaveFocus()
    expect(api.callsTo(CREATE)).toHaveLength(0)

    await user.click(method('GCash'))
    expect(screen.queryByText('Choose how it was paid.')).not.toBeInTheDocument()
  })

  it('offers the six methods in order', async () => {
    mockApi(routes())
    renderApp(NEW)
    const group = await screen.findByRole('group', { name: 'Paid by' })

    const names = within(group).getAllByRole('radio').map((radio) => radio.closest('label')?.textContent)

    expect(names).toEqual(['Cash', 'GCash', 'Maya', 'Card', 'Bank transfer', 'Other'])
  })

  it('shows the change for cash against the current total, and never sends it', async () => {
    const user = userEvent.setup()
    const api = mockApi(discountRoutes())
    renderApp(NEW)
    await addProduct(user, /Paracetamol/)
    await user.click(method('Cash'))
    const received = screen.getByLabelText('Cash received (optional)')
    expect(screen.queryByLabelText('Reference number (optional)')).not.toBeInTheDocument()

    await user.type(received, '100')
    expect(screen.getByRole('status')).toHaveTextContent('Not enough')

    // The discount takes the total from 112 to 80 after the cash was typed.
    await chooseSenior(user)
    expect(screen.getByRole('status')).toHaveTextContent('Change ₱20.00')

    await user.type(screen.getByLabelText('Name on ID'), 'Ana')
    await user.type(screen.getByLabelText('ID number'), 'SC-1')
    await press(user)
    await waitFor(() => expect(api.callsTo(CREATE)).toHaveLength(1))
    expect(Object.keys(api.callsTo(CREATE)[0].body as object).sort()).toEqual(['customerName', 'discount', 'id', 'lines', 'paymentMethod', 'source'])
  })

  it('works out no change while the total is not complete', async () => {
    const user = userEvent.setup()
    mockApi(routes())
    renderApp(NEW)
    await screen.findByLabelText('Add a product')
    await user.click(method('Cash'))
    const received = screen.getByLabelText('Cash received (optional)')
    const change = () => screen.getByRole('status')

    // No lines yet.
    await user.type(received, '100')
    expect(change()).toBeEmptyDOMElement()

    await addProduct(user, /Gauze/)
    await addProduct(user, /Paracetamol/)
    expect(change()).toHaveTextContent('Change')

    const quantity = within(line('Gauze')).getByLabelText('Quantity')
    for (const bad of ['', '0', '1.5']) {
      await retype(user, quantity, bad)
      expect(change()).toBeEmptyDOMElement()
    }
    await retype(user, quantity, '1')
    await retype(user, within(line('Gauze')).getByLabelText('Unit price'), '12.')
    expect(change()).toBeEmptyDOMElement()
    // Too little for the part that can be added up is not said either.
    await retype(user, received, '1')
    expect(change()).toBeEmptyDOMElement()
  })

  it('takes commas and a peso sign in cash received, and asks for an amount otherwise, without blocking', async () => {
    const user = userEvent.setup()
    const api = mockApi(routes())
    renderApp(NEW)
    await addProduct(user, /Gauze/)
    await user.click(method('Cash'))
    const received = screen.getByLabelText('Cash received (optional)')

    await retype(user, received, '₱1,000.50')
    expect(screen.getByRole('status')).toHaveTextContent('Change ₱988.50')
    expect(received).not.toHaveAccessibleDescription()

    await retype(user, received, '10 pesos')
    expect(received).toHaveAccessibleDescription('Enter an amount.')
    expect(screen.getByRole('status')).toBeEmptyDOMElement()
    await press(user)
    await waitFor(() => expect(api.callsTo(CREATE)).toHaveLength(1))
  })

  it('keeps the messages on screen while cash received is typed', async () => {
    const user = userEvent.setup()
    mockApi({ ...routes(), [CREATE]: () => jsonResponse(409, { title: 'Not enough stock for Gauze Pad. On hand: 0.' }) })
    renderApp(NEW)
    await addProduct(user, /Gauze/)
    await record(user)
    expect(await screen.findByRole('alert')).toHaveTextContent('Not enough stock')

    await user.type(screen.getByLabelText('Cash received (optional)'), '50')

    expect(screen.getByRole('alert')).toHaveTextContent('Not enough stock')
  })

  it('keeps the chosen method while the sale is being sent', async () => {
    const user = userEvent.setup()
    let answer: (response: Response) => void = () => {}
    mockApi({ ...routes(), [CREATE]: () => new Promise<Response>((resolve) => (answer = resolve)) })
    renderApp(NEW)
    await addProduct(user, /Gauze/)
    await record(user)

    await user.click(method('GCash'))

    expect(method('Cash')).toBeChecked()
    expect(method('GCash')).not.toBeChecked()
    expect(method('GCash')).toHaveAttribute('aria-disabled', 'true')
    answer(jsonResponse(409, { title: 'Not enough stock for Gauze Pad. On hand: 0.' }))
    await screen.findByRole('alert')
  })

  it('takes a reference for other methods, and forgets what no longer applies', async () => {
    const user = userEvent.setup()
    const api = mockApi(routes())
    renderApp(NEW)
    await addProduct(user, /Gauze/)
    await user.click(method('GCash'))
    const reference = () => screen.getByLabelText('Reference number (optional)')
    expect(reference()).toHaveAttribute('maxlength', '60')
    expect(screen.queryByLabelText('Cash received (optional)')).not.toBeInTheDocument()
    await user.type(reference(), 'OLD')

    await user.click(method('Cash'))
    await user.type(screen.getByLabelText('Cash received (optional)'), '50')
    await user.click(method('Maya'))
    expect(reference()).toHaveValue('')
    await user.type(reference(), ' 123 ')
    await user.click(method('Cash'))
    expect(screen.getByLabelText('Cash received (optional)')).toHaveValue('')
    await user.click(method('Maya'))
    await user.type(reference(), ' 456 ')
    await press(user)

    expect(await screen.findByText('Sale recorded.')).toBeInTheDocument()
    expect(api.callsTo(CREATE)[0].body).toMatchObject({ paymentMethod: 'Maya', paymentReference: '456' })
  })

  it('shows the server errors on the payment fields', async () => {
    const user = userEvent.setup()
    mockApi({
      ...routes(),
      [CREATE]: () =>
        jsonResponse(400, {
          errors: { paymentMethod: ['Choose how it was paid.'], paymentReference: ['Reference number is too long.'] },
        }),
    })
    renderApp(NEW)
    await addProduct(user, /Gauze/)
    await user.click(method('Card'))

    await press(user)

    await waitFor(() => expect(method('Cash')).toHaveFocus())
    expect(method('Card')).toHaveAccessibleDescription('Choose how it was paid.')
    expect(screen.getByLabelText('Reference number (optional)')).toHaveAccessibleDescription('Reference number is too long.')
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it.each([
    ['method', { paymentMethod: 'Cash', paymentReference: null }],
    ['reference', { paymentReference: 'OTHER' }],
  ] as const)('warns when a resend finds the sale recorded with another %s', async (_name, stored) => {
    const user = userEvent.setup()
    mockApi({ ...routes(), [CREATE]: ({ body }) => recorded(body as RecordWalkInSale, stored) })
    renderApp(NEW)
    await addProduct(user, /Gauze/)
    await user.click(method('GCash'))
    await user.type(screen.getByLabelText('Reference number (optional)'), '123')

    await press(user)

    expect(
      await screen.findByText('This sale was already recorded before your last changes. The changes were not saved.'),
    ).toBeInTheDocument()
  })
})
