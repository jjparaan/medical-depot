import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { emptyCashCountFields } from './cashCount'
import { CashCountForm } from './CashCountForm'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderRoute } from '@/shared/test/render'

const SAVE = 'PUT /api/admin/cash-counts/today'

function open() {
  const user = userEvent.setup()
  // Refused on purpose: these tests are about what gets sent.
  const api = mockApi({ [SAVE]: () => jsonResponse(500, {}) })
  renderRoute(
    <CashCountForm
      date="2026-12-25"
      replaces={1}
      initial={emptyCashCountFields(1000)}
      message={null}
      onSaved={vi.fn()}
      onConflict={vi.fn()}
      onCancel={vi.fn()}
    />,
  )
  return { user, api }
}

const save = () => screen.getByRole('button', { name: 'Save count' })

describe('CashCountForm, the keyboard', () => {
  it('does not save on Enter in a field: a half-typed count would show the expected amount', async () => {
    const { user, api } = open()

    for (const label of ['₱1000', '₱20', 'Coins', 'Starting cash', 'Cash taken out today', 'What it was for'])
      await user.type(screen.getByLabelText(label), '{Enter}')

    expect(api.callsTo(SAVE)).toHaveLength(0)
  })

  it.each(['{Enter}', ' '])('saves with "%s" on the Save count button', async (key) => {
    const { user, api } = open()
    save().focus()

    await user.keyboard(key)

    await waitFor(() => expect(api.callsTo(SAVE)).toHaveLength(1))
  })

  it('saves on a click', async () => {
    const { user, api } = open()

    await user.click(save())

    await waitFor(() => expect(api.callsTo(SAVE)).toHaveLength(1))
  })
})
