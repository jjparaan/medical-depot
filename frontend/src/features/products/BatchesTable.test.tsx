import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { Batch } from './types'
import { adminProduct } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderRoute } from '@/shared/test/render'
import { BatchesTable } from './BatchesTable'

const PRODUCT_ID = '00000000-0000-4000-8000-0000000000a1'
const BATCHES_PATH = `/api/admin/products/${PRODUCT_ID}/batches`

const batch = (overrides: Partial<Batch> = {}): Batch => ({
  id: 'b1',
  lotNumber: 'A1',
  expiryDate: '2026-12-01',
  quantity: 4,
  status: 'Expired',
  ...overrides,
})

const threeBatches = (): Batch[] => [
  batch(),
  batch({ id: 'b2', lotNumber: 'B2', expiryDate: '2027-01-10', quantity: 3, status: 'ExpiringSoon' }),
  batch({ id: 'b3', lotNumber: 'C3', expiryDate: '2027-06-30', quantity: 0, status: 'Ok' }),
]

const table = () => renderRoute(<BatchesTable product={adminProduct({ tracksExpiry: true })} />)

describe('BatchesTable', () => {
  it('lists lot, expiry date, on hand and a status badge for each batch with stock', async () => {
    mockApi({ [`GET ${BATCHES_PATH}`]: threeBatches })

    table()

    const grid = await screen.findByRole('table', { name: 'Batches' })
    const [expired, soon] = within(grid).getAllByRole('row').slice(1)
    expect(expired).toHaveTextContent('A1')
    expect(expired).toHaveTextContent('Dec 1, 2026')
    expect(expired).toHaveTextContent('4')
    expect(within(expired).getByText('Expired')).toHaveClass('badge--bad')
    expect(soon).toHaveTextContent('B2')
    expect(within(soon).getByText('Expiring soon')).toHaveClass('badge--warn')
  })

  it('says so when a batch has no expiry date', async () => {
    mockApi({ [`GET ${BATCHES_PATH}`]: () => [batch({ expiryDate: null, status: 'Ok' })] })

    table()

    expect(await screen.findByText('No expiry date')).toBeInTheDocument()
  })

  it('hides empty batches until "Show empty batches" is ticked', async () => {
    const user = userEvent.setup()
    mockApi({ [`GET ${BATCHES_PATH}`]: threeBatches })
    table()

    const grid = await screen.findByRole('table', { name: 'Batches' })
    expect(within(grid).queryByText('C3')).not.toBeInTheDocument()

    await user.click(screen.getByLabelText('Show empty batches'))

    expect(within(grid).getByText('C3')).toBeInTheDocument()
  })

  it('reads "No batches with stock." when everything is empty', async () => {
    mockApi({ [`GET ${BATCHES_PATH}`]: () => [batch({ quantity: 0 })] })

    table()

    expect(await screen.findByText('No batches with stock.')).toBeInTheDocument()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
  })

  it('edits a lot and date inline, saves with a PUT and refreshes the list', async () => {
    const user = userEvent.setup()
    let batches = threeBatches()
    const api = mockApi({
      [`GET ${BATCHES_PATH}`]: () => batches,
      [`PUT ${BATCHES_PATH}/b1`]: () => {
        batches = [batch({ lotNumber: 'A1-FIXED', expiryDate: '2028-02-29', status: 'Ok' }), ...batches.slice(1)]
        return batches[0]
      },
    })
    table()

    await user.click(await screen.findByRole('button', { name: 'Edit lot A1' }))
    const lot = screen.getByLabelText('Lot number')
    const expiry = screen.getByLabelText('Expiry date')
    expect(lot).toHaveValue('A1')
    expect(expiry).toHaveValue('2026-12-01')
    await user.clear(lot)
    await user.type(lot, 'A1-FIXED')
    await user.clear(expiry)
    await user.type(expiry, '2028-02-29')
    await user.click(screen.getByRole('button', { name: 'Save lot A1' }))

    await waitFor(() => expect(api.callsTo(`PUT ${BATCHES_PATH}/b1`)).toHaveLength(1))
    expect(api.callsTo(`PUT ${BATCHES_PATH}/b1`)[0].body).toEqual({ lotNumber: 'A1-FIXED', expiryDate: '2028-02-29' })
    expect(await screen.findByText('A1-FIXED')).toBeInTheDocument()
    expect(screen.queryByLabelText('Lot number')).not.toBeInTheDocument()
    expect(api.callsTo(`GET ${BATCHES_PATH}`).length).toBeGreaterThanOrEqual(2)
  })

  it('cancels an edit without saving', async () => {
    const user = userEvent.setup()
    const api = mockApi({ [`GET ${BATCHES_PATH}`]: threeBatches })
    table()

    await user.click(await screen.findByRole('button', { name: 'Edit lot A1' }))
    await user.click(screen.getByRole('button', { name: 'Cancel editing lot A1' }))

    expect(screen.queryByLabelText('Lot number')).not.toBeInTheDocument()
    expect(api.callsTo(`PUT ${BATCHES_PATH}/b1`)).toHaveLength(0)
  })

  it('shows a server error next to the lot field and stays in edit mode', async () => {
    const user = userEvent.setup()
    mockApi({
      [`GET ${BATCHES_PATH}`]: threeBatches,
      [`PUT ${BATCHES_PATH}/b1`]: () =>
        jsonResponse(400, { title: 'Invalid', errors: { lotNumber: ['Another batch already uses this lot number.'] } }),
    })
    table()

    await user.click(await screen.findByRole('button', { name: 'Edit lot A1' }))
    await user.click(screen.getByRole('button', { name: 'Save lot A1' }))

    expect(await screen.findByText('Another batch already uses this lot number.')).toBeInTheDocument()
    expect(screen.getByLabelText('Lot number')).toHaveAccessibleDescription('Another batch already uses this lot number.')
  })

  it('sends no date, not an empty string, when an undated lot is saved without one, and shows the server message by the date', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      [`GET ${BATCHES_PATH}`]: () => [batch({ id: 'b9', lotNumber: 'OPENING', expiryDate: null, status: 'Ok' })],
      [`PUT ${BATCHES_PATH}/b9`]: () =>
        jsonResponse(400, { title: 'Invalid', errors: { expiryDate: ['Expiry date is required.'] } }),
    })
    table()

    await user.click(await screen.findByRole('button', { name: 'Edit lot OPENING' }))
    await user.click(screen.getByRole('button', { name: 'Save lot OPENING' }))

    expect(await screen.findByText('Expiry date is required.')).toBeInTheDocument()
    expect(screen.getByLabelText('Expiry date')).toHaveAccessibleDescription('Expiry date is required.')
    expect(api.callsTo(`PUT ${BATCHES_PATH}/b9`)[0].body).toEqual({ lotNumber: 'OPENING', expiryDate: null })
  })

  it('shows an alert when the list cannot be loaded', async () => {
    mockApi({ [`GET ${BATCHES_PATH}`]: () => jsonResponse(500, {}) })

    table()

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load the batches.')
  })
})

describe('BatchesTable sorting', () => {
  it('starts with the soonest expiry and sorts by the clicked column', async () => {
    const user = userEvent.setup()
    mockApi({ [`GET ${BATCHES_PATH}`]: threeBatches })
    table()
    const grid = await screen.findByRole('table', { name: 'Batches' })
    const lots = () => within(grid).getAllByRole('rowheader').map((cell) => cell.textContent)
    expect(within(grid).getByRole('columnheader', { name: 'Expires' })).toHaveAttribute('aria-sort', 'ascending')
    expect(lots()).toEqual(['A1', 'B2'])

    await user.click(within(grid).getByRole('button', { name: 'On hand' }))
    expect(lots()).toEqual(['B2', 'A1'])
  })
})
