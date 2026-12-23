import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { Order } from './types'
import { signedIn } from '@/shared/test/auth'
import { pickDate } from '@/shared/test/datePicker'
import { purchaseOrder } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'

const GET_ONE = 'GET /api/admin/purchase-orders/o1'
const UPDATE = 'PUT /api/admin/purchase-orders/o1'
const ORDER = 'POST /api/admin/purchase-orders/o1/order'
const CANCEL = 'POST /api/admin/purchase-orders/o1/cancel'
const CLOSE = 'POST /api/admin/purchase-orders/o1/close'
const PAGE = '/admin/purchasing/orders/o1'

/** The order as the server holds it: an action swaps it for `after`, and later reads return that. */
function server(start: Order, after: Partial<Record<string, Order>> = {}) {
  let current = start
  const routes: Record<string, () => unknown> = { ...signedIn('Staff'), [GET_ONE]: () => current }
  for (const [route, next] of Object.entries(after)) {
    routes[route] = () => {
      current = next!
      return current
    }
  }
  return routes
}

const placed = (overrides: Partial<Order> = {}) =>
  purchaseOrder({ status: 'Ordered', orderedAt: '2026-12-21T02:00:00Z', ...overrides })

const actionNames = ['Edit', 'Mark as ordered', 'Receive', 'Edit details', 'Cancel order', 'Close short']
const shownActions = () =>
  actionNames.filter((name) => screen.queryByRole('button', { name }) || screen.queryByRole('link', { name }))

const heading = () => screen.findByRole('heading', { level: 1, name: 'PO-0001' })

describe('OrderPage: what it shows', () => {
  it('shows the header, the lines with what is outstanding, and the receiving history', async () => {
    const line = purchaseOrder().lines[0]
    mockApi(
      server(
        placed({
          status: 'PartlyReceived',
          expectedOn: '2026-12-28',
          notes: 'Deliver to the back door',
          lines: [{ ...line, receivedQuantity: 4 }],
          receipts: [
            { id: 'm1', productName: 'Paracetamol 500mg', quantity: 4, lotNumber: 'LOT-9', createdBy: 'Sam Staff', createdAt: '2026-12-22T03:00:00Z' },
          ],
        }),
      ),
    )

    renderApp(PAGE)

    await heading()
    const summary = screen.getByRole('region', { name: 'Order summary' })
    expect(summary).toHaveTextContent('Acme Medical Supply')
    expect(summary).toHaveTextContent('Partly received')
    expect(summary).toHaveTextContent('Dec 28, 2026')
    expect(summary).toHaveTextContent('Deliver to the back door')
    expect(summary).toHaveTextContent('₱25.00')
    const row = within(screen.getByRole('table', { name: 'Order lines' })).getByRole('row', { name: /Paracetamol/ })
    const cell = (label: string) => row.querySelector(`[data-label="${label}"]`)
    expect(cell('Ordered')).toHaveTextContent('10')
    expect(cell('Received')).toHaveTextContent('4')
    expect(cell('Outstanding')).toHaveTextContent('6')
    const history = screen.getByRole('list', { name: 'Receiving history' })
    expect(history).toHaveTextContent('+4')
    expect(history).toHaveTextContent('lot LOT-9')
    expect(history).toHaveTextContent('Sam Staff')
    expect(screen.getByRole('link', { name: 'Back to orders' })).toHaveAttribute('href', '/admin/purchasing')
  })

  it('says when nothing has been received, and marks a short order', async () => {
    mockApi(server(placed({ status: 'Received', closedShort: true })))

    renderApp(PAGE)

    await heading()
    expect(screen.getByText('Received (short)')).toBeInTheDocument()
    expect(screen.getByText('Nothing received yet.')).toBeInTheDocument()
    const row = within(screen.getByRole('table', { name: 'Order lines' })).getByRole('row', { name: /Paracetamol/ })
    // Nothing more is expected on a finished order.
    expect(row.querySelector('[data-label="Outstanding"]')).toHaveTextContent('0')
  })

  it.each<[Order['status'], string[]]>([
    ['Draft', ['Edit', 'Mark as ordered', 'Cancel order']],
    ['Ordered', ['Receive', 'Edit details', 'Cancel order']],
    ['PartlyReceived', ['Receive', 'Edit details', 'Close short']],
    ['Received', []],
    ['Cancelled', []],
  ])('offers the actions of a %s order', async (status, expected) => {
    mockApi(server(purchaseOrder({ status })))

    renderApp(PAGE)

    await heading()
    expect(shownActions()).toEqual(expected)
  })

  it('links a draft to its edit page', async () => {
    mockApi(server(purchaseOrder()))

    renderApp(PAGE)

    expect(await screen.findByRole('link', { name: 'Edit' })).toHaveAttribute('href', `${PAGE}/edit`)
  })

  it('says when the order does not exist, and when it cannot be loaded', async () => {
    mockApi({ ...signedIn('Staff'), [GET_ONE]: () => jsonResponse(404, {}) })
    const first = renderApp(PAGE)
    expect(await screen.findByRole('alert')).toHaveTextContent('This order does not exist.')
    first.unmount()

    mockApi({ ...signedIn('Staff'), [GET_ONE]: () => jsonResponse(500, {}) })
    renderApp(PAGE)
    expect(await screen.findByRole('alert', {}, { timeout: 5000 })).toHaveTextContent('Could not load the order.')
  })
})

describe('OrderPage: actions', () => {
  it('marks a draft as ordered at once', async () => {
    const user = userEvent.setup()
    const api = mockApi(server(purchaseOrder(), { [ORDER]: placed() }))
    renderApp(PAGE)

    await user.click(await screen.findByRole('button', { name: 'Mark as ordered' }))

    expect(await screen.findByText('Order marked as ordered.')).toBeInTheDocument()
    expect(await screen.findByRole('button', { name: 'Receive' })).toBeInTheDocument()
    expect(api.callsTo(ORDER)).toHaveLength(1)
    // The button that was pressed is gone, so focus goes to the order's heading.
    await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus())
  })

  it('shows why the server refused, and reads the order again', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...server(purchaseOrder()),
      [ORDER]: () => jsonResponse(409, { title: 'Acme Medical Supply is inactive.' }),
    })
    renderApp(PAGE)

    await user.click(await screen.findByRole('button', { name: 'Mark as ordered' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Acme Medical Supply is inactive.')
    await waitFor(() => expect(api.callsTo(GET_ONE)).toHaveLength(2))
  })

  it('says when an action fails for another reason', async () => {
    const user = userEvent.setup()
    mockApi({ ...server(purchaseOrder()), [ORDER]: () => jsonResponse(500, {}) })
    renderApp(PAGE)

    await user.click(await screen.findByRole('button', { name: 'Mark as ordered' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not update the order.')
  })

  it.each([
    { open: 'Cancel order', keep: 'Keep order', route: CANCEL, start: placed(), after: 'Cancelled' as const, toast: 'Order cancelled.' },
    { open: 'Close short', keep: 'Keep open', route: CLOSE, start: placed({ status: 'PartlyReceived' }), after: 'Received' as const, toast: 'Order closed short.' },
  ])('asks before "$open", and does it only when confirmed', async ({ open, keep, route, start, after, toast }) => {
    const user = userEvent.setup()
    const api = mockApi(server(start, { [route]: placed({ status: after }) }))
    renderApp(PAGE)

    await user.click(await screen.findByRole('button', { name: open }))
    const dialog = screen.getByRole('dialog')
    await user.click(within(dialog).getByRole('button', { name: keep }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(api.callsTo(route)).toHaveLength(0)
    expect(screen.getByRole('button', { name: open })).toHaveFocus()

    await user.click(screen.getByRole('button', { name: open }))
    await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: open }))

    expect(await screen.findByText(toast)).toBeInTheDocument()
    expect(api.callsTo(route)).toHaveLength(1)
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    await waitFor(() => expect(shownActions()).toEqual([]))
    await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus())
  })

  it('closes the confirmation on a conflict and shows the sentence on the page', async () => {
    const user = userEvent.setup()
    mockApi({
      ...server(placed()),
      [CANCEL]: () => jsonResponse(409, { title: 'Only a draft or ordered order can be cancelled. This order is received.' }),
    })
    renderApp(PAGE)

    await user.click(await screen.findByRole('button', { name: 'Cancel order' }))
    await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Cancel order' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('This order is received.')
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('keeps the confirmation open when the request fails', async () => {
    const user = userEvent.setup()
    mockApi({ ...server(placed()), [CANCEL]: () => jsonResponse(500, {}) })
    renderApp(PAGE)

    await user.click(await screen.findByRole('button', { name: 'Cancel order' }))
    const dialog = screen.getByRole('dialog')
    await user.click(within(dialog).getByRole('button', { name: 'Cancel order' }))

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('Could not update the order.')
  })
})

describe('OrderPage: edit details', () => {
  const open = async (user: ReturnType<typeof userEvent.setup>) => {
    await user.click(await screen.findByRole('button', { name: 'Edit details' }))
    return screen.getByRole('dialog', { name: 'Edit details' })
  }

  it('saves the expected date and notes of a placed order', async () => {
    const user = userEvent.setup()
    const saved = placed({ expectedOn: '2026-12-30', notes: 'Call first' })
    const api = mockApi(server(placed({ notes: 'Old' }), { [UPDATE]: saved }))
    renderApp(PAGE)

    const dialog = await open(user)
    await pickDate(user, '2026-12-30', /Expected date/)
    await user.clear(within(dialog).getByLabelText('Notes'))
    await user.type(within(dialog).getByLabelText('Notes'), ' Call first ')
    await user.click(within(dialog).getByRole('button', { name: 'Save' }))

    expect(await screen.findByText('Order saved.')).toBeInTheDocument()
    expect(api.callsTo(UPDATE)[0].body).toEqual({
      supplierId: 's1', expectedOn: '2026-12-30', notes: 'Call first', lines: [{ productId: 'p1', quantity: 10, unitCost: 2.5 }],
    })
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Order summary' })).toHaveTextContent('Call first')
  })

  it('can clear the date and the notes', async () => {
    const user = userEvent.setup()
    const api = mockApi(server(placed({ expectedOn: '2026-12-30', notes: 'Old' }), { [UPDATE]: placed() }))
    renderApp(PAGE)

    const dialog = await open(user)
    await user.click(within(dialog).getByRole('button', { name: 'Clear expected date' }))
    expect(within(dialog).getByRole('button', { name: /Expected date/ })).toHaveFocus()
    await user.clear(within(dialog).getByLabelText('Notes'))
    await user.click(within(dialog).getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(api.callsTo(UPDATE)).toHaveLength(1))
    expect(api.callsTo(UPDATE)[0].body).toMatchObject({ expectedOn: null, notes: null })
  })

  it('shows the server message next to the notes', async () => {
    const user = userEvent.setup()
    mockApi({
      ...server(placed()),
      [UPDATE]: () => jsonResponse(400, { errors: { notes: ['Notes must be 1000 characters or fewer.'] } }),
    })
    renderApp(PAGE)

    const dialog = await open(user)
    await user.click(within(dialog).getByRole('button', { name: 'Save' }))

    expect(await within(dialog).findByText('Notes must be 1000 characters or fewer.')).toBeInTheDocument()
    expect(within(dialog).getByLabelText('Notes')).toBeInvalid()
  })

  it('shows the sentence when the order can no longer be edited', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...server(placed()),
      [UPDATE]: () => jsonResponse(409, { title: 'This order is received and can no longer be edited.' }),
    })
    renderApp(PAGE)

    const dialog = await open(user)
    await user.click(within(dialog).getByRole('button', { name: 'Save' }))

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('can no longer be edited.')
    await waitFor(() => expect(api.callsTo(GET_ONE)).toHaveLength(2))
  })
})

describe('OrderPage sorting', () => {
  it('keeps the lines as entered until a column is clicked', async () => {
    const user = userEvent.setup()
    const line = purchaseOrder().lines[0]
    mockApi(
      server(
        placed({
          lines: [
            { ...line, id: 'l1', productName: 'Mask', quantity: 5, unitCost: 1, receivedQuantity: 0 },
            { ...line, id: 'l2', productName: 'Gauze', quantity: 2, unitCost: 9, receivedQuantity: 0 },
          ],
        }),
      ),
    )
    renderApp(PAGE)
    const table = await screen.findByRole('table', { name: 'Order lines' })
    const names = () => within(table).getAllByRole('rowheader').map((cell) => cell.textContent?.split(' ')[0])
    expect(names()).toEqual(['Mask', 'Gauze'])

    await user.click(within(table).getByRole('button', { name: 'Product' }))
    expect(names()).toEqual(['Gauze', 'Mask'])
    await user.click(within(table).getByRole('button', { name: 'Line total' }))
    expect(names()).toEqual(['Mask', 'Gauze'])
  })
})
