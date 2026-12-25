import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { signedIn } from '@/shared/test/auth'
import { sale } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import type { MockRequest } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'
import type { Sale } from './types'

const GET_ONE = 'GET /api/admin/sales/s1'
const CHANGE = 'PUT /api/admin/sales/s1/payment'

const gcash = (overrides: Partial<Sale> = {}) => sale({ paymentMethod: 'GCash', paymentReference: '123', ...overrides })

async function open(put: (request: MockRequest) => unknown, shown: () => Sale = () => gcash()) {
  const user = userEvent.setup()
  const api = mockApi({ ...signedIn('Owner'), [GET_ONE]: shown, [CHANGE]: put })
  renderApp('/admin/sales/s1')
  await user.click(await screen.findByRole('button', { name: 'Change payment' }))
  const dialog = within(await screen.findByRole('dialog', { name: 'Change payment' }))
  return { user, api, dialog }
}

const save = 'Save payment'

describe('ChangePaymentModal', () => {
  it('starts from how the sale was paid, without a cash received field', async () => {
    const { user, dialog } = await open(() => gcash())

    expect(dialog.getByRole('radio', { name: 'GCash' })).toBeChecked()
    expect(dialog.getByLabelText('Reference number (optional)')).toHaveValue('123')
    await user.click(dialog.getByRole('radio', { name: 'Cash' }))
    expect(dialog.queryByLabelText('Cash received (optional)')).not.toBeInTheDocument()
    expect(dialog.queryByLabelText('Reference number (optional)')).not.toBeInTheDocument()
  })

  it('opens on the chosen method and keeps Tab inside the dialog from it', async () => {
    const { user, dialog } = await open(() => gcash())
    const chosen = dialog.getByRole('radio', { name: 'GCash' })

    expect(chosen).toHaveFocus()
    await user.tab({ shift: true })
    expect(dialog.getByRole('button', { name: save })).toHaveFocus()
    await user.tab()
    expect(chosen).toHaveFocus()
  })

  it('saves the new method, says so and returns focus to its button', async () => {
    let current = gcash()
    const { user, api, dialog } = await open(
      () => (current = gcash({ paymentMethod: 'Maya', paymentReference: '999' })),
      () => current,
    )

    await user.click(dialog.getByRole('radio', { name: 'Maya' }))
    await user.clear(dialog.getByLabelText('Reference number (optional)'))
    await user.type(dialog.getByLabelText('Reference number (optional)'), ' 999 ')
    await user.click(dialog.getByRole('button', { name: save }))

    expect(await screen.findByText('Payment changed.')).toBeInTheDocument()
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(api.callsTo(CHANGE)[0].body).toEqual({ paymentMethod: 'Maya', paymentReference: '999' })
    expect(await screen.findByText('Reference no. 999')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Change payment' })).toHaveFocus()
  })

  it('asks for a method on an older sale before sending anything', async () => {
    const { user, api, dialog } = await open(
      () => gcash(),
      () => gcash({ paymentMethod: null, paymentReference: null }),
    )

    await user.click(dialog.getByRole('button', { name: save }))

    expect(dialog.getByRole('radio', { name: 'Cash' })).toHaveAccessibleDescription('Choose how it was paid.')
    expect(dialog.getByRole('radio', { name: 'Cash' })).toHaveFocus()
    expect(api.callsTo(CHANGE)).toHaveLength(0)
  })

  it('shows a server error on its field', async () => {
    const { user, dialog } = await open(() =>
      jsonResponse(400, { errors: { paymentReference: ['Reference number must be 60 characters or fewer.'] } }),
    )

    await user.click(dialog.getByRole('button', { name: save }))

    await waitFor(() =>
      expect(dialog.getByLabelText('Reference number (optional)')).toHaveAccessibleDescription(
        'Reference number must be 60 characters or fewer.',
      ),
    )
    expect(dialog.queryByRole('alert')).not.toBeInTheDocument()
    expect(dialog.getByLabelText('Reference number (optional)')).toHaveFocus()
  })

  it('shows the sentence of a conflict and reads the sale again', async () => {
    let current = gcash()
    const { user, api, dialog } = await open(
      () => {
        current = gcash({ status: 'Voided' })
        return jsonResponse(409, { title: 'This sale is voided.' })
      },
      () => current,
    )

    await user.click(dialog.getByRole('button', { name: save }))

    expect(await dialog.findByRole('alert')).toHaveTextContent('This sale is voided.')
    await waitFor(() => expect(api.callsTo(GET_ONE)).toHaveLength(2))
    await user.click(dialog.getByRole('button', { name: 'Cancel' }))
    // The button went with the voided sale.
    expect(screen.queryByRole('button', { name: 'Change payment' })).not.toBeInTheDocument()
    expect(screen.getByRole('heading', { level: 1 })).toHaveFocus()
  })
})
