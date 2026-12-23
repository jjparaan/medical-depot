import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { signedIn } from '@/shared/test/auth'
import { pickDate } from '@/shared/test/datePicker'
import { productOption, purchaseOrder, supplier } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'

const SUPPLIERS = 'GET /api/admin/suppliers'
const OPTIONS = 'GET /api/admin/purchase-orders/product-options'
const CREATE = 'POST /api/admin/purchase-orders'
const GET_ONE = 'GET /api/admin/purchase-orders/o1'
const UPDATE = 'PUT /api/admin/purchase-orders/o1'
const NEW = '/admin/purchasing/orders/new'
const EDIT = '/admin/purchasing/orders/o1/edit'

const gauze = productOption({ id: 'p2', name: 'Gauze Pad', sku: 'GZ-1', costPrice: 10, tracksExpiry: false })
const routes = () => ({
  ...signedIn('Staff'),
  [SUPPLIERS]: () => [supplier(), supplier({ id: 's2', name: 'Old Traders', isActive: false })],
  [OPTIONS]: () => [productOption(), gauze],
})

type Typist = ReturnType<typeof userEvent.setup>

async function addProduct(user: Typist, name: RegExp) {
  await user.type(screen.getByLabelText('Add a product'), 'a')
  const results = await screen.findByRole('list', { name: 'Matching products' })
  await user.click(within(results).getByRole('button', { name }))
}

async function chooseSupplier(user: Typist) {
  await screen.findByRole('option', { name: 'Acme Medical Supply' })
  await user.selectOptions(screen.getByLabelText('Supplier'), 's1')
}

const line = (name: string) => screen.getByRole('group', { name: new RegExp(name) })
const save = (user: Typist) => user.click(screen.getByRole('button', { name: 'Save order' }))

async function setNumber(user: Typist, input: HTMLElement, value: string) {
  await user.clear(input)
  if (value) await user.type(input, value)
}

describe('OrderFormPage: new order', () => {
  it('offers only active suppliers', async () => {
    mockApi(routes())

    renderApp(NEW)

    expect(await screen.findByRole('option', { name: 'Acme Medical Supply' })).toBeInTheDocument()
    expect(screen.queryByRole('option', { name: /Old Traders/ })).not.toBeInTheDocument()
  })

  it('says when suppliers cannot be loaded', async () => {
    mockApi({ ...routes(), [SUPPLIERS]: () => jsonResponse(500, {}) })

    renderApp(NEW)

    expect(await screen.findByText('Could not load the suppliers.')).toBeInTheDocument()
  })

  it('points to the suppliers page when there is no active supplier', async () => {
    mockApi({ ...routes(), [SUPPLIERS]: () => [] })

    renderApp(NEW)

    expect(await screen.findByRole('link', { name: 'Add a supplier first' })).toHaveAttribute('href', '/admin/purchasing/suppliers')
  })

  it('searches products, prefills the cost price, totals the lines and will not add a product twice', async () => {
    const user = userEvent.setup()
    const api = mockApi(routes())
    renderApp(NEW)
    await screen.findByLabelText('Add a product')
    expect(screen.getByText('No lines yet.')).toBeInTheDocument()
    expect(api.callsTo(OPTIONS)).toHaveLength(0)

    await addProduct(user, /Paracetamol/)

    expect(api.callsTo(OPTIONS)[0].url.searchParams.get('search')).toBe('a')
    expect(screen.getByLabelText('Add a product')).toHaveValue('')
    const first = line('Paracetamol')
    expect(within(first).getByLabelText('Quantity')).toHaveValue(1)
    expect(within(first).getByLabelText('Unit cost')).toHaveValue(2.5)
    await setNumber(user, within(first).getByLabelText('Quantity'), '4')
    expect(first).toHaveTextContent('Line total ₱10.00')

    await addProduct(user, /Gauze/)
    expect(screen.getByText('Order total ₱20.00')).toBeInTheDocument()

    await user.type(screen.getByLabelText('Add a product'), 'a')
    const results = await screen.findByRole('list', { name: 'Matching products' })
    const again = within(results).getByRole('button', { name: /Paracetamol/ })
    expect(again).toBeDisabled()
    expect(again).toHaveTextContent('Already on the order')

    await user.click(screen.getByRole('button', { name: 'Remove Paracetamol 500mg' }))
    expect(screen.queryByRole('group', { name: /Paracetamol/ })).not.toBeInTheDocument()
    expect(screen.getByText('Order total ₱10.00')).toBeInTheDocument()
  })

  it('says when no product matches and when the search fails', async () => {
    const user = userEvent.setup()
    let fail = false
    mockApi({ ...routes(), [OPTIONS]: () => (fail ? jsonResponse(500, {}) : []) })
    renderApp(NEW)

    await user.type(await screen.findByLabelText('Add a product'), 'zzz')
    expect(await screen.findByText('No products match.')).toBeInTheDocument()

    fail = true
    await user.type(screen.getByLabelText('Add a product'), 'q')
    expect(await screen.findByText('Could not search products.')).toBeInTheDocument()
  })

  it('creates the draft, shows a toast and goes to the order page', async () => {
    const user = userEvent.setup()
    const created = purchaseOrder({ id: 'o9' })
    const api = mockApi({
      ...routes(),
      [CREATE]: () => jsonResponse(201, created),
      'GET /api/admin/purchase-orders/o9': () => created,
    })
    renderApp(NEW)
    await chooseSupplier(user)
    await pickDate(user, '2026-12-28', /Expected date/)
    await user.type(screen.getByLabelText('Notes'), ' Rush ')
    await addProduct(user, /Gauze/)
    await setNumber(user, within(line('Gauze')).getByLabelText('Quantity'), '3')
    await setNumber(user, within(line('Gauze')).getByLabelText('Unit cost'), '9.75')

    await save(user)

    expect(await screen.findByText('Order saved.')).toBeInTheDocument()
    expect(api.callsTo(CREATE)[0].body).toEqual({
      supplierId: 's1', expectedOn: '2026-12-28', notes: 'Rush', lines: [{ productId: 'p2', quantity: 3, unitCost: 9.75 }],
    })
    expect(await screen.findByRole('heading', { name: 'PO-0001' })).toBeInTheDocument()
  })

  it('can clear the expected date', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...routes(), [CREATE]: () => jsonResponse(201, purchaseOrder()) })
    renderApp(NEW)
    await chooseSupplier(user)
    await pickDate(user, '2026-12-28', /Expected date/)
    await user.click(screen.getByRole('button', { name: 'Clear expected date' }))
    expect(screen.getByRole('button', { name: /^Expected date/ })).toHaveFocus()
    await addProduct(user, /Gauze/)

    await save(user)

    await waitFor(() => expect(api.callsTo(CREATE)).toHaveLength(1))
    expect(api.callsTo(CREATE)[0].body).toMatchObject({ expectedOn: null, notes: null })
  })

  it('checks the form before sending it', async () => {
    const user = userEvent.setup()
    const api = mockApi(routes())
    renderApp(NEW)
    await screen.findByRole('option', { name: 'Acme Medical Supply' })

    await save(user)

    expect(screen.getByLabelText('Supplier')).toHaveAccessibleDescription('Choose a supplier.')
    expect(screen.getByText('Add 1 to 100 lines.')).toBeInTheDocument()

    await addProduct(user, /Gauze/)
    await setNumber(user, within(line('Gauze')).getByLabelText('Quantity'), '1.5')
    await setNumber(user, within(line('Gauze')).getByLabelText('Unit cost'), '')
    await save(user)

    expect(within(line('Gauze')).getByLabelText('Quantity')).toHaveAccessibleDescription('Quantity must be a whole number from 1 to 1,000,000.')
    expect(within(line('Gauze')).getByLabelText('Unit cost')).toHaveAccessibleDescription('Enter a unit cost of 0 or more.')
    expect(api.callsTo(CREATE)).toHaveLength(0)
  })

  it('puts server errors on their lines, also after a line is removed', async () => {
    const user = userEvent.setup()
    mockApi({
      ...routes(),
      [CREATE]: () =>
        jsonResponse(400, {
          title: 'One or more validation errors occurred.',
          errors: {
            supplierId: ['This supplier is inactive.'],
            'lines[1].unitCost': ['Unit cost must be between 0 and 1,000,000.'],
            'lines[1].productId': ['Product does not exist.'],
          },
        }),
    })
    renderApp(NEW)
    await chooseSupplier(user)
    await addProduct(user, /Paracetamol/)
    await addProduct(user, /Gauze/)

    await save(user)

    expect(await screen.findByText('This supplier is inactive.')).toBeInTheDocument()
    expect(within(line('Gauze')).getByLabelText('Unit cost')).toHaveAccessibleDescription('Unit cost must be between 0 and 1,000,000.')
    expect(within(line('Gauze')).getByText('Product does not exist.')).toBeInTheDocument()
    expect(within(line('Paracetamol')).getByLabelText('Unit cost')).not.toHaveAttribute('aria-invalid')

    await user.click(screen.getByRole('button', { name: 'Remove Paracetamol 500mg' }))
    expect(within(line('Gauze')).getByLabelText('Unit cost')).toHaveAttribute('aria-invalid', 'true')
  })

  it('shows a message when the save fails', async () => {
    const user = userEvent.setup()
    mockApi({ ...routes(), [CREATE]: () => jsonResponse(500, {}) })
    renderApp(NEW)
    await chooseSupplier(user)
    await addProduct(user, /Gauze/)

    await save(user)

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not save the order.')
  })
})

describe('OrderFormPage: focus and timing', () => {
  it('returns focus to the product search after a product is picked', async () => {
    const user = userEvent.setup()
    mockApi(routes())
    renderApp(NEW)
    await screen.findByLabelText('Add a product')

    await addProduct(user, /Gauze/)

    expect(screen.getByLabelText('Add a product')).toHaveFocus()
  })

  it('moves focus to a neighbouring line when one is removed, and to the search when none is left', async () => {
    const user = userEvent.setup()
    mockApi(routes())
    renderApp(NEW)
    await screen.findByLabelText('Add a product')
    await addProduct(user, /Paracetamol/)
    await addProduct(user, /Gauze/)

    await user.click(screen.getByRole('button', { name: 'Remove Paracetamol 500mg' }))
    expect(line('Gauze')).toHaveFocus()

    await user.click(screen.getByRole('button', { name: 'Remove Gauze Pad' }))
    expect(screen.getByLabelText('Add a product')).toHaveFocus()
  })

  it('forgets the errors of a removed line', async () => {
    const user = userEvent.setup()
    mockApi(routes())
    renderApp(NEW)
    await chooseSupplier(user)
    await addProduct(user, /Gauze/)
    await setNumber(user, within(line('Gauze')).getByLabelText('Quantity'), '0')
    await save(user)

    await user.click(screen.getByRole('button', { name: 'Remove Gauze Pad' }))
    await addProduct(user, /Gauze/)

    expect(within(line('Gauze')).getByLabelText('Quantity')).not.toHaveAttribute('aria-invalid')
  })

  it('moves focus to the first invalid field when the form is not sent', async () => {
    const user = userEvent.setup()
    mockApi(routes())
    renderApp(NEW)
    await screen.findByRole('option', { name: 'Acme Medical Supply' })
    await addProduct(user, /Gauze/)
    await setNumber(user, within(line('Gauze')).getByLabelText('Quantity'), '0')

    await save(user)
    expect(screen.getByLabelText('Supplier')).toHaveFocus()

    await chooseSupplier(user)
    await save(user)
    expect(within(line('Gauze')).getByLabelText('Quantity')).toHaveFocus()
  })

  it.each([
    ['are loading', () => new Promise(() => {})],
    ['could not be loaded', () => jsonResponse(500, {})],
  ])('cannot save while the suppliers %s', async (_, suppliers) => {
    mockApi({ ...routes(), [SUPPLIERS]: suppliers })

    renderApp(NEW)

    expect(await screen.findByRole('button', { name: 'Save order' })).toBeDisabled()
  })

  it('stays where the user went if they leave before the save returns', async () => {
    const user = userEvent.setup()
    let answer: (response: Response) => void = () => {}
    mockApi({
      ...routes(),
      [CREATE]: () => new Promise<Response>((resolve) => (answer = resolve)),
      'GET /api/admin/purchase-orders': () => ({ items: [], total: 0, page: 1, pageSize: 20 }),
    })
    renderApp(NEW)
    await chooseSupplier(user)
    await addProduct(user, /Gauze/)
    await save(user)
    await user.click(screen.getByRole('link', { name: 'Cancel' }))
    await screen.findByText('No purchase orders found.')

    answer(jsonResponse(201, purchaseOrder()))

    expect(await screen.findByText('Order saved.')).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'PO-0001' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'All' })).toBeInTheDocument()
  })
})

describe('OrderFormPage: editing a draft', () => {
  const draft = () => purchaseOrder({ expectedOn: '2026-12-28', notes: 'Call first' })

  it('shows a loading line, then the order, and saves it', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...routes(), [GET_ONE]: draft, [UPDATE]: draft })
    renderApp(EDIT)

    expect(await screen.findByText('Loading order…')).toBeInTheDocument()
    expect(await screen.findByRole('heading', { name: 'Edit PO-0001' })).toBeInTheDocument()
    await screen.findByRole('option', { name: 'Acme Medical Supply' })
    expect(screen.getByLabelText('Supplier')).toHaveValue('s1')
    expect(screen.getByLabelText('Notes')).toHaveValue('Call first')
    expect(within(line('Paracetamol')).getByLabelText('Quantity')).toHaveValue(10)
    await setNumber(user, within(line('Paracetamol')).getByLabelText('Quantity'), '12')

    await save(user)

    expect(await screen.findByText('Order saved.')).toBeInTheDocument()
    expect(api.callsTo(UPDATE)[0].body).toEqual({
      supplierId: 's1', expectedOn: '2026-12-28', notes: 'Call first', lines: [{ productId: 'p1', quantity: 12, unitCost: 2.5 }],
    })
    expect(await screen.findByRole('heading', { name: 'PO-0001' })).toBeInTheDocument()
  })

  it('warns that line changes were not saved when the order was placed meanwhile', async () => {
    const user = userEvent.setup()
    mockApi({ ...routes(), [GET_ONE]: draft, [UPDATE]: () => purchaseOrder({ status: 'Ordered' }) })
    renderApp(EDIT)
    await screen.findByRole('option', { name: 'Acme Medical Supply' })

    await save(user)

    expect(
      await screen.findByText('This order was placed meanwhile: your supplier and line changes were not saved.'),
    ).toBeInTheDocument()
    expect(screen.queryByText('Order saved.')).not.toBeInTheDocument()
    expect(await screen.findByRole('heading', { name: 'PO-0001' })).toBeInTheDocument()
  })

  it("shows the server's sentence when the order can no longer be edited", async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...routes(),
      [GET_ONE]: draft,
      [UPDATE]: () => jsonResponse(409, { title: 'This order is cancelled and can no longer be edited.' }),
    })
    renderApp(EDIT)
    await screen.findByRole('option', { name: 'Acme Medical Supply' })

    await save(user)

    expect(await screen.findByRole('alert')).toHaveTextContent('This order is cancelled and can no longer be edited.')
    // What is cached about the order is out of date now.
    await waitFor(() => expect(api.callsTo(GET_ONE)).toHaveLength(2))
  })

  it('asks for another supplier when the one on the draft is inactive', async () => {
    mockApi({ ...routes(), [GET_ONE]: () => purchaseOrder({ supplierId: 's2', supplierName: 'Old Traders' }) })

    renderApp(EDIT)

    expect(await screen.findByText('Old Traders is inactive. Choose another supplier.')).toBeInTheDocument()
    expect(screen.getByLabelText('Supplier')).toHaveValue('')
  })

  it('does not offer the form for an order that is no longer a draft', async () => {
    mockApi({ ...routes(), [GET_ONE]: () => purchaseOrder({ status: 'Ordered' }) })

    renderApp(EDIT)

    expect(await screen.findByRole('heading', { name: 'PO-0001' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Save order' })).not.toBeInTheDocument()
  })

  it.each([
    [404, 'This order does not exist.'],
    [500, 'Could not load the order. Please try again.'],
  ])('says why the order is not shown (%i)', async (status, message) => {
    mockApi({ ...routes(), [GET_ONE]: () => jsonResponse(status, {}) })

    renderApp(EDIT)

    expect(await screen.findByRole('alert')).toHaveTextContent(message)
  })
})
