import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useQuery } from '@tanstack/react-query'
import { describe, expect, it } from 'vitest'
import { FollowUpControl } from './FollowUpControl'
import type { Inquiry } from './types'
import { daysFromTodayInManila as daysFromToday, formatDateOnly, todayInManila } from '@/shared/lib/format'
import { signedIn } from '@/shared/test/auth'
import { dayLabel, pickDate } from '@/shared/test/datePicker'
import { inquiry } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import type { MockRequest } from '@/shared/test/mockApi'
import { renderRoute } from '@/shared/test/render'

const FOLLOW_UP = 'PUT /api/admin/inquiries/i1/follow-up'
const PROBE = 'GET /api/admin/probe'

/** An `['admin', ...]` query, standing in for the lists and counts that must refresh after a change. */
function AdminProbe() {
  useQuery({ queryKey: ['admin', 'probe'], queryFn: () => fetch('/api/admin/probe').then((response) => response.json()) })
  return null
}

function setup(inquiryOverrides: Partial<Inquiry> = {}, put: (request: MockRequest) => unknown = () => inquiry()) {
  const api = mockApi({ ...signedIn('Staff'), [FOLLOW_UP]: put, [PROBE]: () => ({}) })
  renderRoute(
    <>
      <AdminProbe />
      <FollowUpControl inquiry={inquiry(inquiryOverrides)} />
    </>,
  )
  return api
}

const dateButton = () => screen.getByRole('button', { name: /Follow-up date/ })

describe('FollowUpControl', () => {
  it('reads "No follow-up set" with a Set follow-up button when there is no date', () => {
    setup()
    expect(screen.getByText('No follow-up set')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Set follow-up for Maria Santos' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Follow-up date/ })).not.toBeInTheDocument()
  })

  it('shows the date readably with a Change button and no badge when it is later than today', () => {
    const later = daysFromToday(5)
    setup({ followUpOn: later })
    expect(screen.getByText(`Follow up ${formatDateOnly(later)}`)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Change follow-up for Maria Santos' })).toBeInTheDocument()
    expect(screen.queryByText('Overdue')).not.toBeInTheDocument()
    expect(screen.queryByText('Due today')).not.toBeInTheDocument()
    expect(screen.queryByText('No follow-up set')).not.toBeInTheDocument()
  })

  it('flags a past date as Overdue', () => {
    setup({ followUpOn: daysFromToday(-2) })
    const badge = screen.getByText('Overdue')
    expect(badge).toHaveClass('badge', 'badge--bad')
  })

  it('flags today as Due today', () => {
    setup({ followUpOn: todayInManila() })
    expect(screen.getByText('Due today')).toHaveClass('badge')
    expect(screen.queryByText('Overdue')).not.toBeInTheDocument()
  })

  it('shows nothing at all for a Closed inquiry', () => {
    setup({ status: 'Closed' })
    expect(screen.queryByText('No follow-up set')).not.toBeInTheDocument()
    expect(screen.queryByRole('button')).not.toBeInTheDocument()
  })

  it('opens an empty form with the calendar showing, today the first pickable day, and no Clear', async () => {
    const user = userEvent.setup()
    setup()
    await user.click(screen.getByRole('button', { name: 'Set follow-up for Maria Santos' }))

    expect(dateButton()).toHaveTextContent('Pick a date')
    expect(screen.getByRole('dialog', { name: 'Choose a date' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: dayLabel(todayInManila()) })).toBeEnabled()
    expect(screen.getByRole('button', { name: dayLabel(daysFromToday(-1)) })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Save' })).toBeDisabled()
    expect(screen.queryByRole('button', { name: 'Clear' })).not.toBeInTheDocument()
  })

  it('saves the picked date, closes the form and refreshes admin data', async () => {
    const user = userEvent.setup()
    const api = setup()
    await waitFor(() => expect(api.callsTo(PROBE)).toHaveLength(1))
    await user.click(screen.getByRole('button', { name: 'Set follow-up for Maria Santos' }))

    const date = daysFromToday(3)
    await pickDate(user, date)
    await user.click(screen.getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(api.callsTo(FOLLOW_UP)).toHaveLength(1))
    expect(await screen.findByText('Follow-up saved.')).toBeInTheDocument()
    expect(api.callsTo(FOLLOW_UP)[0].body).toEqual({ followUpOn: date })
    await waitFor(() => expect(screen.queryByRole('button', { name: /Follow-up date/ })).not.toBeInTheDocument())
    await waitFor(() => expect(api.callsTo(PROBE)).toHaveLength(2))
  })

  it('prefills Change with the current date and Clear sends null', async () => {
    const user = userEvent.setup()
    const current = daysFromToday(4)
    const api = setup({ followUpOn: current })
    await user.click(screen.getByRole('button', { name: 'Change follow-up for Maria Santos' }))

    expect(dateButton()).toHaveTextContent(formatDateOnly(current))
    await user.click(screen.getByRole('button', { name: 'Clear' }))

    await waitFor(() => expect(api.callsTo(FOLLOW_UP)).toHaveLength(1))
    expect(await screen.findByText('Follow-up cleared.')).toBeInTheDocument()
    expect(api.callsTo(FOLLOW_UP)[0].body).toEqual({ followUpOn: null })
    await waitFor(() => expect(screen.queryByRole('button', { name: /Follow-up date/ })).not.toBeInTheDocument())
  })

  it('prefills a date of today as it is', async () => {
    const user = userEvent.setup()
    const today = todayInManila()
    setup({ followUpOn: today })
    await user.click(screen.getByRole('button', { name: 'Change follow-up for Maria Santos' }))

    expect(dateButton()).toHaveTextContent(formatDateOnly(today))
    expect(screen.getByRole('button', { name: 'Save' })).toBeEnabled()
  })

  it('leaves an overdue date blank so Save needs a new pick', async () => {
    const user = userEvent.setup()
    setup({ followUpOn: daysFromToday(-2) })
    await user.click(screen.getByRole('button', { name: 'Change follow-up for Maria Santos' }))
    expect(dateButton()).toHaveTextContent('Pick a date')
    expect(screen.getByRole('button', { name: 'Save' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Clear' })).toBeEnabled()
    await pickDate(user, daysFromToday(2))
    expect(screen.getByRole('button', { name: 'Save' })).toBeEnabled()
  })

  it('puts focus in the calendar on open and returns it to the Set button on Cancel', async () => {
    const user = userEvent.setup()
    setup()
    await user.click(screen.getByRole('button', { name: 'Set follow-up for Maria Santos' }))
    await waitFor(() => expect(screen.getByRole('button', { name: dayLabel(todayInManila()) })).toHaveFocus())

    await user.click(screen.getByRole('button', { name: 'Cancel' }))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Set follow-up for Maria Santos' })).toHaveFocus())
  })

  it('returns focus to the Set button after a successful save', async () => {
    const user = userEvent.setup()
    setup()
    await user.click(screen.getByRole('button', { name: 'Set follow-up for Maria Santos' }))
    await pickDate(user, daysFromToday(3))
    await user.click(screen.getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(screen.queryByRole('button', { name: /Follow-up date/ })).not.toBeInTheDocument())
    await waitFor(() => expect(screen.getByRole('button', { name: 'Set follow-up for Maria Santos' })).toHaveFocus())
  })

  it('Cancel closes the form without calling the server', async () => {
    const user = userEvent.setup()
    const api = setup({ followUpOn: daysFromToday(4) })
    await user.click(screen.getByRole('button', { name: 'Change follow-up for Maria Santos' }))
    await user.click(screen.getByRole('button', { name: 'Cancel' }))

    expect(screen.queryByRole('button', { name: /Follow-up date/ })).not.toBeInTheDocument()
    expect(api.callsTo(FOLLOW_UP)).toHaveLength(0)
  })

  it('shows a field error from the server in an alert, keeps the form open and refreshes', async () => {
    const user = userEvent.setup()
    const api = setup({}, () => jsonResponse(400, { title: 'Invalid', errors: { followUpOn: ['Pick today or a later date.'] } }))
    await waitFor(() => expect(api.callsTo(PROBE)).toHaveLength(1))
    await user.click(screen.getByRole('button', { name: 'Set follow-up for Maria Santos' }))
    await pickDate(user, daysFromToday(1))
    await user.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Pick today or a later date.')
    expect(dateButton()).toBeInTheDocument()
    await waitFor(() => expect(api.callsTo(PROBE)).toHaveLength(2))
  })

  it('shows the 409 sentence for an inquiry that closed under us and refreshes', async () => {
    const user = userEvent.setup()
    const api = setup({}, () => jsonResponse(409, { title: 'A closed inquiry has no follow-up.' }))
    await waitFor(() => expect(api.callsTo(PROBE)).toHaveLength(1))
    await user.click(screen.getByRole('button', { name: 'Set follow-up for Maria Santos' }))
    await pickDate(user, daysFromToday(1))
    await user.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('A closed inquiry has no follow-up.')
    await waitFor(() => expect(api.callsTo(PROBE)).toHaveLength(2))
  })

  it('shows a generic message when the save fails any other way', async () => {
    const user = userEvent.setup()
    setup({}, () => jsonResponse(500, { title: 'Server error' }))
    await user.click(screen.getByRole('button', { name: 'Set follow-up for Maria Santos' }))
    await pickDate(user, daysFromToday(1))
    await user.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not save the follow-up. Please try again.')
  })
})
