import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { signedIn } from '@/shared/test/auth'
import { mockApi } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'
import { ROUTES, reportsServer, salesDay } from './reportsFixtures'

describe('Daily sales, one day', () => {
  it('keeps a sale without a payment method last when sorting by Paid by, both ways', async () => {
    const day = salesDay()
    const methods = ['Maya', null, 'Cash'] as const
    day.sales = methods.map((paymentMethod, i) => ({ ...day.sales[0], id: `s${i}`, paymentMethod }))
    mockApi({ ...signedIn('Owner'), ...reportsServer({ [ROUTES.salesDay]: () => day }) })
    const user = userEvent.setup()
    renderApp('/admin/reports?report=sales&from=2026-12-22&to=2026-12-24&day=2026-12-24')
    const table = await screen.findByRole('table', { name: 'Sales' })
    const paidBy = () => within(table).getAllByRole('row').slice(1).map((row) => within(row).getAllByRole('cell').slice(-1)[0].textContent)
    const header = within(table).getByRole('button', { name: 'Paid by' })

    await user.click(header)
    expect(paidBy()).toEqual(['Cash', 'Maya', 'Not recorded'])
    await user.click(header)
    expect(paidBy()).toEqual(['Maya', 'Cash', 'Not recorded'])
  })
})
