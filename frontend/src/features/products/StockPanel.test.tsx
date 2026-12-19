import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { StockMovement } from './types'
import { signedIn } from '@/shared/test/auth'
import { adminCategory, adminProduct } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderApp, renderRoute } from '@/shared/test/render'
import { StockPanel } from './StockPanel'

const URL_PATH = '/api/admin/products/00000000-0000-4000-8000-0000000000a1/stock-movements'

const movement = (overrides: Partial<StockMovement> = {}): StockMovement => ({
  id: 'm1',
  quantityChange: 10,
  reason: 'Received',
  note: 'Opening stock',
  batchId: null,
  lotNumber: null,
  createdBy: 'Sam Staff',
  createdAt: '2026-02-01T09:00:00Z',
  ...overrides,
})

function setup(history: StockMovement[] = [movement()], onPost?: () => unknown) {
  return mockApi({
    [`GET ${URL_PATH}`]: () => history,
    [`POST ${URL_PATH}`]: onPost ?? (() => movement()),
  })
}

const panel = (stock = 5, reorderLevel = 10) =>
  renderRoute(<StockPanel product={adminProduct({ stockOnHand: stock, reorderLevel })} />)

async function record(user: ReturnType<typeof userEvent.setup>, reason: string, quantity: string, note = '') {
  await user.selectOptions(await screen.findByLabelText('Reason'), reason)
  await user.type(screen.getByLabelText('Quantity'), quantity)
  if (note) await user.type(screen.getByLabelText('Note'), note)
  await user.click(screen.getByRole('button', { name: 'Record movement' }))
}

describe('StockPanel', () => {
  it('shows stock on hand, a low-stock warning and the history', async () => {
    setup([movement(), movement({ id: 'm2', quantityChange: -5, reason: 'Sold', note: null })])

    panel(5, 10)

    expect(await screen.findByText('Low stock')).toBeInTheDocument()
    expect(screen.getByText(/On hand/)).toHaveTextContent('5')
    const history = await screen.findByRole('list', { name: 'Stock history' })
    const [received, sold] = within(history).getAllByRole('listitem')
    expect(received).toHaveTextContent('+10')
    expect(received).toHaveTextContent('Received')
    expect(received).toHaveTextContent('Opening stock')
    expect(received).toHaveTextContent('Sam Staff')
    expect(sold).toHaveTextContent('-5')
  })

  it('records received stock as a positive change and clears the form', async () => {
    const user = userEvent.setup()
    const api = setup()
    panel()

    await record(user, 'Received', '10', 'Delivery')

    await waitFor(() => expect(api.callsTo(`POST ${URL_PATH}`)).toHaveLength(1))
    expect(api.callsTo(`POST ${URL_PATH}`)[0].body).toEqual({ quantityChange: 10, reason: 'Received', note: 'Delivery' })
    await waitFor(() => expect(screen.getByLabelText('Quantity')).toHaveValue(null))
  })

  it.each<[string, number, number]>([
    ['Sold', 3, -3],
    ['Damaged', 2, -2],
    ['Expired', 1, -1],
    ['Returned', 4, 4],
  ])('records %s as a signed quantity', async (reason, entered, sent) => {
    const user = userEvent.setup()
    const api = setup()
    panel()

    await record(user, reason, String(entered))

    await waitFor(() => expect(api.callsTo(`POST ${URL_PATH}`)).toHaveLength(1))
    expect(api.callsTo(`POST ${URL_PATH}`)[0].body).toEqual({ quantityChange: sent, reason, note: null })
  })

  it('asks for a direction only for adjustments', async () => {
    const user = userEvent.setup()
    const api = setup()
    panel()

    expect(screen.queryByLabelText('Direction')).not.toBeInTheDocument()
    await user.selectOptions(await screen.findByLabelText('Reason'), 'Adjustment')
    await user.selectOptions(screen.getByLabelText('Direction'), 'Decrease')
    await user.type(screen.getByLabelText('Quantity'), '2')
    await user.type(screen.getByLabelText('Note'), 'Recount')
    await user.click(screen.getByRole('button', { name: 'Record movement' }))

    await waitFor(() => expect(api.callsTo(`POST ${URL_PATH}`)).toHaveLength(1))
    expect(api.callsTo(`POST ${URL_PATH}`)[0].body).toEqual({ quantityChange: -2, reason: 'Adjustment', note: 'Recount' })
  })

  it('requires a whole number of at least 1 before calling the API', async () => {
    const user = userEvent.setup()
    const api = setup()
    panel()

    await user.click(await screen.findByRole('button', { name: 'Record movement' }))

    expect(screen.getByText('Enter a whole number between 1 and 2147483647.')).toBeInTheDocument()
    expect(api.callsTo(`POST ${URL_PATH}`)).toHaveLength(0)
  })

  it('shows the server message when there is not enough stock', async () => {
    const user = userEvent.setup()
    setup([movement()], () =>
      jsonResponse(400, { title: 'Invalid', errors: { quantityChange: ['Not enough stock. On hand: 2.'] } }),
    )
    panel(2, 1)

    await record(user, 'Sold', '5')

    expect(await screen.findByText('Not enough stock. On hand: 2.')).toBeInTheDocument()
  })

  it('rejects quantities beyond the int32 range without calling the API', async () => {
    const user = userEvent.setup()
    const api = setup()
    panel()

    await record(user, 'Received', '3000000000')

    expect(screen.getByText('Enter a whole number between 1 and 2147483647.')).toBeInTheDocument()
    expect(api.callsTo(`POST ${URL_PATH}`)).toHaveLength(0)
  })

  it('accepts the largest allowed quantity', async () => {
    const user = userEvent.setup()
    const api = setup()
    panel()

    await record(user, 'Sold', '2147483647')

    await waitFor(() => expect(api.callsTo(`POST ${URL_PATH}`)).toHaveLength(1))
    expect(api.callsTo(`POST ${URL_PATH}`)[0].body).toEqual({ quantityChange: -2147483647, reason: 'Sold', note: null })
  })

  it('shows an alert when the server rejects with an error key the panel does not render', async () => {
    const user = userEvent.setup()
    setup([movement()], () => jsonResponse(400, { title: 'Invalid', errors: { '$.quantityChange': ['bad'] } }))
    panel()

    await record(user, 'Received', '5')

    expect(await screen.findByRole('alert')).toHaveTextContent('bad')
  })

  it('shows an alert when the server rejects with no field errors', async () => {
    const user = userEvent.setup()
    setup([movement()], () => jsonResponse(400, { title: 'Bad request' }))
    panel()

    await record(user, 'Received', '5')

    expect(await screen.findByRole('alert')).toHaveTextContent('Bad request')
  })

  it('shows an alert when the request fails outright', async () => {
    const user = userEvent.setup()
    setup([movement()], () => jsonResponse(500, {}))
    panel()

    await record(user, 'Received', '5')

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not record the movement.')
  })

  it('shows a recognised field error on the field without the generic alert', async () => {
    const user = userEvent.setup()
    setup([movement()], () =>
      jsonResponse(400, { title: 'Invalid', errors: { quantityChange: ['Not enough stock. On hand: 3'] } }),
    )
    panel(3, 1)

    await record(user, 'Sold', '5')

    expect(await screen.findByText('Not enough stock. On hand: 3')).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })
})

describe('product page integration', () => {
  it('shows the stock panel when editing a product but not when creating one', async () => {
    mockApi({
      ...signedIn('Staff'),
      'GET /api/admin/categories': () => [adminCategory()],
      'GET /api/admin/products/00000000-0000-4000-8000-0000000000a1': () => adminProduct(),
      [`GET ${URL_PATH}`]: () => [movement()],
    })

    renderApp('/admin/products/00000000-0000-4000-8000-0000000000a1')

    expect(await screen.findByRole('heading', { name: 'Stock' })).toBeInTheDocument()
    expect(await screen.findByRole('list', { name: 'Stock history' })).toBeInTheDocument()
  })

  it('refetches the history and the stock on hand after a movement is recorded', async () => {
    const user = userEvent.setup()
    let onHand = 5
    const history = [movement({ id: 'm1', quantityChange: 5 })]
    const api = mockApi({
      ...signedIn('Staff'),
      'GET /api/admin/categories': () => [adminCategory()],
      'GET /api/admin/products/00000000-0000-4000-8000-0000000000a1': () => adminProduct({ stockOnHand: onHand }),
      [`GET ${URL_PATH}`]: () => [...history],
      [`POST ${URL_PATH}`]: () => {
        onHand += 7
        history.unshift(movement({ id: 'm2', quantityChange: 7, reason: 'Received', note: 'Delivery' }))
        return history[0]
      },
    })
    renderApp('/admin/products/00000000-0000-4000-8000-0000000000a1')

    expect(await screen.findByText(/On hand/)).toHaveTextContent('5')
    expect(api.callsTo(`GET ${URL_PATH}`)).toHaveLength(1)

    await record(user, 'Received', '7', 'Delivery')

    await waitFor(() => expect(screen.getByText(/On hand/)).toHaveTextContent('12'))
    const list = await screen.findByRole('list', { name: 'Stock history' })
    await waitFor(() => expect(within(list).getAllByRole('listitem')).toHaveLength(2))
    expect(within(list).getAllByRole('listitem')[0]).toHaveTextContent('+7')
    expect(api.callsTo(`GET ${URL_PATH}`).length).toBeGreaterThanOrEqual(2)
    expect(api.callsTo('GET /api/admin/products/00000000-0000-4000-8000-0000000000a1').length).toBeGreaterThanOrEqual(2)
  })

  it('does not show the stock panel on the new-product page', async () => {
    mockApi({ ...signedIn('Staff'), 'GET /api/admin/categories': () => [adminCategory()] })

    renderApp('/admin/products/new')

    expect(await screen.findByRole('heading', { name: 'New product' })).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Stock' })).not.toBeInTheDocument()
  })
})
