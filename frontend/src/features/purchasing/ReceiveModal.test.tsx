import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { Order, OrderLine } from './types'
import { signedIn } from '@/shared/test/auth'
import { purchaseOrder } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderApp, renderRoute } from '@/shared/test/render'
import { ReceiveModal } from './ReceiveModal'

const GET_ONE = 'GET /api/admin/purchase-orders/o1'
const RECEIVE = 'POST /api/admin/purchase-orders/o1/receipts'

const line = (overrides: Partial<OrderLine>): OrderLine => ({ ...purchaseOrder().lines[0], ...overrides })
const gauze = line({ id: 'l2', productId: 'p2', productName: 'Gauze Pad', sku: 'GZ-1', tracksExpiry: false, quantity: 5 })
const done = line({ id: 'l3', productId: 'p3', productName: 'Thermometer', sku: 'TH-1', quantity: 2, receivedQuantity: 2 })
const order = (lines: OrderLine[] = [line({ receivedQuantity: 3 }), gauze, done], overrides: Partial<Order> = {}) =>
  purchaseOrder({ status: 'PartlyReceived', lines, ...overrides })

type Typist = ReturnType<typeof userEvent.setup>

async function open(user: Typist) {
  await user.click(await screen.findByRole('button', { name: 'Receive' }))
  return screen.getByRole('dialog', { name: 'Receive PO-0001' })
}

const row = (name: string) => screen.getByRole('group', { name: new RegExp(name) })
const quantity = (name: string) => within(row(name)).getByLabelText('Quantity')
const submit = (user: Typist) => user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Receive' }))

async function setValue(user: Typist, input: HTMLElement, value: string) {
  await user.clear(input)
  if (value) await user.type(input, value)
}

const refused = (errors: Record<string, string[]>) => () => jsonResponse(400, { errors })

function setup(routes: Record<string, () => unknown> = {}, start = order()) {
  const api = mockApi({ ...signedIn('Staff'), [GET_ONE]: () => start, ...routes })
  renderApp('/admin/purchasing/orders/o1')
  return api
}

describe('ReceiveModal', () => {
  it('lists the outstanding lines, prefilled, with lot and expiry only for tracked products', async () => {
    const user = userEvent.setup()
    setup()

    await open(user)

    expect(quantity('Paracetamol')).toHaveValue(7)
    expect(quantity('Gauze')).toHaveValue(5)
    expect(screen.queryByRole('group', { name: /Thermometer/ })).not.toBeInTheDocument()
    expect(within(row('Paracetamol')).getByLabelText('Lot number')).toBeInTheDocument()
    expect(within(row('Paracetamol')).getByLabelText('Expiry date')).toHaveAttribute('type', 'date')
    expect(within(row('Gauze')).queryByLabelText('Lot number')).not.toBeInTheDocument()
    expect(within(row('Gauze')).queryByLabelText('Expiry date')).not.toBeInTheDocument()
  })

  it('sends the quantities with lot and expiry, then shows the received order', async () => {
    const user = userEvent.setup()
    let current = order()
    const received = order([line({ receivedQuantity: 10 }), { ...gauze, receivedQuantity: 5 }, done], { status: 'Received' })
    const api = mockApi({
      ...signedIn('Staff'),
      [GET_ONE]: () => current,
      [RECEIVE]: () => (current = received),
    })
    renderApp('/admin/purchasing/orders/o1')
    await open(user)
    await user.type(within(row('Paracetamol')).getByLabelText('Lot number'), ' LOT-1 ')
    await user.type(within(row('Paracetamol')).getByLabelText('Expiry date'), '2027-06-30')

    await submit(user)

    expect(await screen.findByText('Stock received.')).toBeInTheDocument()
    expect(api.callsTo(RECEIVE)[0].body).toEqual({
      lines: [
        { lineId: 'l1', quantity: 7, lotNumber: 'LOT-1', expiryDate: '2027-06-30' },
        { lineId: 'l2', quantity: 5 },
      ],
    })
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Receive' })).not.toBeInTheDocument()
    await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus())
  })

  it('leaves out lines set to 0', async () => {
    const user = userEvent.setup()
    const api = setup({ [RECEIVE]: () => order() })
    await open(user)
    await setValue(user, quantity('Paracetamol'), '0')
    await setValue(user, quantity('Gauze'), '2')

    await submit(user)

    await waitFor(() => expect(api.callsTo(RECEIVE)).toHaveLength(1))
    expect(api.callsTo(RECEIVE)[0].body).toEqual({ lines: [{ lineId: 'l2', quantity: 2 }] })
  })

  it('checks the quantities before sending', async () => {
    const user = userEvent.setup()
    const api = setup()
    await open(user)

    await setValue(user, quantity('Paracetamol'), '8')
    await setValue(user, quantity('Gauze'), '')
    await submit(user)
    expect(row('Paracetamol')).toHaveTextContent('At most 7 still to receive.')
    expect(row('Gauze')).toHaveTextContent('Enter a whole number, or 0 to skip this line.')
    expect(quantity('Paracetamol')).toHaveFocus()

    await setValue(user, quantity('Paracetamol'), '0')
    await setValue(user, quantity('Gauze'), '0')
    await submit(user)
    expect(screen.getByRole('alert')).toHaveTextContent('Enter a quantity for at least one line.')
    expect(api.callsTo(RECEIVE)).toHaveLength(0)
  })

  it('puts server errors on the right row when an earlier line was skipped', async () => {
    const user = userEvent.setup()
    const tracked = line({ id: 'l2', productName: 'Amoxicillin', sku: 'AMX', quantity: 4 })
    setup(
      {
        [RECEIVE]: refused({
          'lines[0].quantity': ['At most 3 still to receive.'],
          'lines[0].lotNumber': ['Lot number is required.'],
          'lines[0].expiryDate': ['Expiry date is required.'],
        }),
      },
      order([line({}), tracked]),
    )
    await open(user)
    await setValue(user, quantity('Paracetamol'), '0')

    await submit(user)

    expect(await within(row('Amoxicillin')).findByText('Lot number is required.')).toBeInTheDocument()
    expect(row('Amoxicillin')).toHaveTextContent('At most 3 still to receive.')
    expect(within(row('Amoxicillin')).getByLabelText('Expiry date')).toBeInvalid()
    expect(row('Paracetamol')).not.toHaveTextContent('required')
    expect(within(row('Amoxicillin')).getByLabelText('Quantity')).toHaveFocus()
    expect(within(row('Paracetamol')).getByLabelText('Quantity')).toBeValid()
  })

  it('shows a lot or date error on an untracked row (tracking switched off meanwhile)', async () => {
    const user = userEvent.setup()
    let tracks = true
    const api = mockApi({
      ...signedIn('Staff'),
      [GET_ONE]: () => order([line({ tracksExpiry: tracks })]),
      [RECEIVE]: () => {
        tracks = false
        return jsonResponse(400, { errors: { 'lines[0].lotNumber': ['This product does not track expiry.'] } })
      },
    })
    renderApp('/admin/purchasing/orders/o1')
    await open(user)
    await user.type(within(row('Paracetamol')).getByLabelText('Lot number'), 'LOT-1')

    await submit(user)

    await waitFor(() => expect(within(row('Paracetamol')).queryByLabelText('Lot number')).not.toBeInTheDocument())
    expect(row('Paracetamol')).toHaveTextContent('This product does not track expiry.')

    await submit(user)
    await waitFor(() => expect(api.callsTo(RECEIVE)).toHaveLength(2))
    expect(api.callsTo(RECEIVE)[1].body).toEqual({ lines: [{ lineId: 'l1', quantity: 10 }] })
  })

  it('still says what was wrong with a line that someone else has received in full', async () => {
    const user = userEvent.setup()
    let received = 0
    mockApi({
      ...signedIn('Staff'),
      [GET_ONE]: () => order([line({ receivedQuantity: received }), gauze]),
      [RECEIVE]: () => {
        received = 10
        return jsonResponse(400, { errors: { 'lines[0].quantity': ['At most 0 still to receive.'] } })
      },
    })
    renderApp('/admin/purchasing/orders/o1')
    await open(user)

    await submit(user)

    await waitFor(() => expect(screen.queryByRole('group', { name: /Paracetamol/ })).not.toBeInTheDocument())
    expect(screen.getByRole('alert')).toHaveTextContent('Paracetamol 500mg: At most 0 still to receive.')
  })

  it('shows the sentence of a conflict and reads the order again', async () => {
    const user = userEvent.setup()
    let status: Order['status'] = 'PartlyReceived'
    mockApi({
      ...signedIn('Staff'),
      [GET_ONE]: () => order(undefined, { status }),
      [RECEIVE]: () => {
        status = 'Received'
        return jsonResponse(409, { title: 'Only an ordered or partly received order can be received. This order is received.' })
      },
    })
    renderApp('/admin/purchasing/orders/o1')
    const dialog = await open(user)

    await submit(user)

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('This order is received.')
    await waitFor(() => expect(within(dialog).getByRole('button', { name: 'Receive' })).toBeDisabled())
  })

  it('says so when nothing is left to receive (finished elsewhere while the dialog was open)', () => {
    renderRoute(
      <ReceiveModal
        order={order(undefined, { status: 'Received' })}
        returnFocusTo={{ current: null }}
        onClose={() => {}}
        onReceived={() => {}}
      />,
    )

    expect(screen.getByRole('alert')).toHaveTextContent('There is nothing left to receive on this order.')
    expect(screen.getByRole('button', { name: 'Receive' })).toBeDisabled()
  })

  it('warns to check the history when the outcome is unknown', async () => {
    const user = userEvent.setup()
    const api = setup({ [RECEIVE]: () => jsonResponse(500, {}) })
    await open(user)

    await submit(user)

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not receive the stock. Check the receiving history before trying again.')
    await waitFor(() => expect(api.callsTo(GET_ONE)).toHaveLength(2))
  })

  it('cannot be sent twice, or closed, while it is being sent', async () => {
    const user = userEvent.setup()
    let finish: (response: Response) => void = () => {}
    const api = setup({ [RECEIVE]: () => new Promise<Response>((resolve) => (finish = resolve)) })
    const dialog = await open(user)
    const button = within(dialog).getByRole('button', { name: 'Receive' })

    await user.dblClick(button)
    await waitFor(() => expect(button).toBeDisabled())
    expect(within(dialog).getByRole('button', { name: 'Cancel' })).toBeDisabled()
    await user.keyboard('{Escape}')
    expect(screen.getByRole('dialog')).toBeInTheDocument()
    expect(api.callsTo(RECEIVE)).toHaveLength(1)

    finish(jsonResponse(200, order()))
    expect(await screen.findByText('Stock received.')).toBeInTheDocument()
  })
})
