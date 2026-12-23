import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { onlineManager, useQuery } from '@tanstack/react-query'
import { afterEach, describe, expect, it } from 'vitest'
import { useAuth } from '@/features/auth'
import { signedIn } from '@/shared/test/auth'
import { sale } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import type { MockRequest } from '@/shared/test/mockApi'
import { renderRoute } from '@/shared/test/render'
import { formatDateTime } from '@/shared/lib/format'
import { SaleDetails } from './SaleDetails'

const VOID = 'POST /api/admin/sales/s1/void'

const PROBE = 'GET /api/admin/probe'

/** Shows the signed-in name once /auth/me has loaded, so a test can wait for the permissions deterministically. */
function AuthProbe() {
  const { user } = useAuth()
  return <span>{user?.fullName}</span>
}

/** An `['admin', ...]` query, standing in for any cached admin data (the Inquiries list) that a 409 should refresh. */
function AdminProbe() {
  useQuery({ queryKey: ['admin', 'probe'], queryFn: () => fetch('/api/admin/probe').then((response) => response.json()) })
  return null
}

function setup(role: 'Owner' | 'Staff', post: (request: MockRequest) => unknown = () => sale({ status: 'Voided' })) {
  const api = mockApi({ ...signedIn(role), [VOID]: post, [PROBE]: () => ({}) })
  renderRoute(
    <>
      <AuthProbe />
      <AdminProbe />
      <SaleDetails sale={sale()} />
    </>,
  )
  return api
}

const voidButton = () => screen.findByRole('button', { name: 'Void sale' })
const reason = () => screen.getByLabelText('Reason')
const confirm = () => within(screen.getByRole('dialog')).getByRole('button', { name: 'Void sale' })

async function openDialog(user: ReturnType<typeof userEvent.setup>) {
  await user.click(await voidButton())
  await screen.findByRole('dialog')
}

afterEach(() => onlineManager.setOnline(true))

describe('SaleDetails', () => {
  it('fails to void at once when offline instead of voiding later', async () => {
    const user = userEvent.setup()
    const api = setup('Owner', () => {
      throw new TypeError('Failed to fetch')
    })
    await openDialog(user)
    await user.type(reason(), 'Oops')
    onlineManager.setOnline(false)

    await user.click(confirm())

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not void the sale. Please try again.')
    expect(api.callsTo(VOID)).toHaveLength(1)
  })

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
    setup('Staff')
    // The permissions load asynchronously; wait until the signed-in user is known before asserting the absence.
    await screen.findByText('Test Staff')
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
    expect(await screen.findByText('Sale voided. The stock is back.')).toBeInTheDocument()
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

  it('refetches admin data after a 409 so a stale Void sale button can refresh', async () => {
    const user = userEvent.setup()
    const api = setup('Owner', () => jsonResponse(409, { title: 'This sale is already voided.' }))
    await openDialog(user)
    await waitFor(() => expect(api.callsTo(PROBE)).toHaveLength(1))

    await user.type(reason(), 'Oops')
    await user.click(confirm())

    await screen.findByRole('alert')
    await waitFor(() => expect(api.callsTo(PROBE)).toHaveLength(2))
  })

  it('clears the form-level alert once the reason is edited', async () => {
    const user = userEvent.setup()
    setup('Owner', () => jsonResponse(409, { title: 'This sale is already voided.' }))
    await openDialog(user)

    await user.type(reason(), 'Oops')
    await user.click(confirm())
    await screen.findByRole('alert')

    await user.type(reason(), '!')

    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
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
