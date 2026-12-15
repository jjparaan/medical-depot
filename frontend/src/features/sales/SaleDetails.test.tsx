import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { signedIn } from '@/shared/test/auth'
import { sale } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import type { MockRequest } from '@/shared/test/mockApi'
import { renderRoute } from '@/shared/test/render'
import { formatDateTime } from '@/shared/lib/format'
import { SaleDetails } from './SaleDetails'

const VOID = 'POST /api/admin/sales/s1/void'

function setup(role: 'Owner' | 'Staff', post: (request: MockRequest) => unknown = () => sale({ status: 'Voided' })) {
  const api = mockApi({ ...signedIn(role), [VOID]: post })
  renderRoute(<SaleDetails sale={sale()} />)
  return api
}

const voidButton = () => screen.findByRole('button', { name: 'Void sale' })
const reason = () => screen.getByLabelText('Reason')
const confirm = () => within(screen.getByRole('dialog')).getByRole('button', { name: 'Void sale' })

async function openDialog(user: ReturnType<typeof userEvent.setup>) {
  await user.click(await voidButton())
  await screen.findByRole('dialog')
}

describe('SaleDetails', () => {
  it('shows each line, the total and who sold it and when', async () => {
    setup('Staff')

    const details = screen.getByLabelText('Sale details')
    expect(within(details).getByText('1 × Digital BP Monitor')).toBeInTheDocument()
    expect(within(details).getByText('₱1,200.00 each')).toBeInTheDocument()
    expect(within(details).getByText('₱1,200.00')).toBeInTheDocument()
    expect(within(details).getByText('Total ₱1,200.00')).toBeInTheDocument()
    expect(within(details).getByText(`Sold by Test Staff on ${formatDateTime('2026-03-02T09:00:00Z')}`)).toBeInTheDocument()
  })

  it('offers Void sale to an owner but not to staff', async () => {
    setup('Owner')
    expect(await voidButton()).toBeInTheDocument()
  })

  it('does not offer Void sale to staff', async () => {
    const api = setup('Staff')
    // The permissions load asynchronously; wait for them before asserting the absence.
    await waitFor(() => expect(api.callsTo('GET /api/auth/me')).toHaveLength(1))
    await new Promise((resolve) => setTimeout(resolve, 50))
    expect(screen.queryByRole('button', { name: 'Void sale' })).not.toBeInTheDocument()
  })

  it('needs a reason, posts it trimmed once and closes the dialog', async () => {
    const user = userEvent.setup()
    const api = setup('Owner')
    await openDialog(user)

    expect(screen.getByRole('dialog', { name: 'Void sale' })).toBeInTheDocument()
    expect(reason()).toHaveAttribute('maxlength', '500')
    expect(confirm()).toBeDisabled()
    await user.type(reason(), '   ')
    expect(confirm()).toBeDisabled()
    await user.type(reason(), '  Customer returned it  ')
    expect(confirm()).toBeEnabled()

    await user.click(confirm())

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(api.callsTo(VOID)).toHaveLength(1)
    expect(api.callsTo(VOID)[0].body).toEqual({ reason: 'Customer returned it' })
  })

  it('shows a 400 on the reason under the field', async () => {
    const user = userEvent.setup()
    setup('Owner', () => jsonResponse(400, { title: 'Validation failed', errors: { reason: ['A reason is required.'] } }))
    await openDialog(user)

    await user.type(reason(), 'Oops')
    await user.click(confirm())

    expect(await screen.findByText('A reason is required.')).toBeInTheDocument()
    expect(reason()).toHaveAttribute('aria-invalid', 'true')
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(screen.getByRole('dialog')).toBeInTheDocument()
  })

  it('shows a 409 as a form-level alert and keeps the dialog open', async () => {
    const user = userEvent.setup()
    setup('Owner', () => jsonResponse(409, { title: 'This sale is already voided.' }))
    await openDialog(user)

    await user.type(reason(), 'Oops')
    await user.click(confirm())

    expect(await screen.findByRole('alert')).toHaveTextContent('This sale is already voided.')
    expect(screen.getByRole('dialog')).toBeInTheDocument()
  })

  it('shows a network error as a form-level alert', async () => {
    const user = userEvent.setup()
    setup('Owner', () => {
      throw new TypeError('Failed to fetch')
    })
    await openDialog(user)

    await user.type(reason(), 'Oops')
    await user.click(confirm())

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not void the sale. Please try again.')
  })

  it('closes on Cancel and on Escape without posting', async () => {
    const user = userEvent.setup()
    const api = setup('Owner')
    await openDialog(user)
    await user.type(reason(), 'Changed my mind')

    await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Cancel' }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()

    await user.click(await voidButton())
    await screen.findByRole('dialog')
    await user.keyboard('{Escape}')
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(api.callsTo(VOID)).toHaveLength(0)
  })
})
