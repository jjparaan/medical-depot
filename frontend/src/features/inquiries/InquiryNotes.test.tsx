import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useQuery } from '@tanstack/react-query'
import { describe, expect, it } from 'vitest'
import { InquiryNotes } from './InquiryNotes'
import type { Inquiry } from './types'
import { formatDateTime } from '@/shared/lib/format'
import { signedIn } from '@/shared/test/auth'
import { inquiry, inquiryNote } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import type { MockRequest } from '@/shared/test/mockApi'
import { renderRoute } from '@/shared/test/render'

const NOTES = 'POST /api/admin/inquiries/i1/notes'
const PROBE = 'GET /api/admin/probe'

function AdminProbe() {
  useQuery({ queryKey: ['admin', 'probe'], queryFn: () => fetch('/api/admin/probe').then((response) => response.json()) })
  return null
}

function setup(inquiryOverrides: Partial<Inquiry> = {}, post: (request: MockRequest) => unknown = () => inquiryNote()) {
  const api = mockApi({ ...signedIn('Staff'), [NOTES]: post, [PROBE]: () => ({}) })
  renderRoute(
    <>
      <AdminProbe />
      <InquiryNotes inquiry={inquiry(inquiryOverrides)} />
    </>,
  )
  return api
}

const toggle = (count: number) => screen.getByRole('button', { name: `Notes (${count}) for Maria Santos` })
const noteBox = () => screen.getByLabelText('Note for Maria Santos')
const addButton = () => screen.getByRole('button', { name: 'Add note for Maria Santos' })

const twoNotes = [
  inquiryNote({ id: 'n2', text: 'Quoted 1,200 pesos.', createdAt: '2026-03-04T09:00:00Z', authorName: 'Pat Owner' }),
  inquiryNote({ id: 'n1', text: 'Left a voicemail.', createdAt: '2026-03-02T09:00:00Z', authorName: 'Test Staff' }),
]

describe('InquiryNotes', () => {
  it('is collapsed by default and shows the note count on the toggle', () => {
    setup({ notes: twoNotes })
    expect(toggle(2)).toHaveAttribute('aria-expanded', 'false')
    expect(screen.queryByText('Quoted 1,200 pesos.')).not.toBeInTheDocument()
    expect(screen.queryByLabelText('Note for Maria Santos')).not.toBeInTheDocument()
  })

  it('expands to list the notes in the order given with author, time and text', async () => {
    const user = userEvent.setup()
    setup({ notes: twoNotes })
    await user.click(toggle(2))

    expect(toggle(2)).toHaveAttribute('aria-expanded', 'true')
    const items = within(screen.getByRole('list', { name: 'Notes for Maria Santos' })).getAllByRole('listitem')
    expect(items).toHaveLength(2)
    expect(items[0]).toHaveTextContent('Pat Owner')
    expect(items[0]).toHaveTextContent(formatDateTime('2026-03-04T09:00:00Z'))
    expect(items[0]).toHaveTextContent('Quoted 1,200 pesos.')
    expect(items[1]).toHaveTextContent('Left a voicemail.')
  })

  it('says "No notes yet." when there are none, and collapses again on a second click', async () => {
    const user = userEvent.setup()
    setup()
    await user.click(toggle(0))
    expect(screen.getByText('No notes yet.')).toBeInTheDocument()

    await user.click(toggle(0))
    expect(screen.queryByText('No notes yet.')).not.toBeInTheDocument()
    expect(toggle(0)).toHaveAttribute('aria-expanded', 'false')
  })

  it('limits the note to 1000 characters and keeps Add note disabled while it is blank', async () => {
    const user = userEvent.setup()
    setup()
    await user.click(toggle(0))

    expect(noteBox()).toHaveAttribute('maxlength', '1000')
    expect(addButton()).toBeDisabled()
    await user.type(noteBox(), '   ')
    expect(addButton()).toBeDisabled()
    await user.type(noteBox(), 'x')
    expect(addButton()).toBeEnabled()
  })

  it('posts the trimmed note, clears the box, stays open and refreshes admin data', async () => {
    const user = userEvent.setup()
    const api = setup()
    await waitFor(() => expect(api.callsTo(PROBE)).toHaveLength(1))
    await user.click(toggle(0))
    await user.type(noteBox(), '  Wants a callback after 5pm  ')
    await user.click(addButton())

    await waitFor(() => expect(api.callsTo(NOTES)).toHaveLength(1))
    expect(await screen.findByText('Note added.')).toBeInTheDocument()
    expect(api.callsTo(NOTES)[0].body).toEqual({ text: 'Wants a callback after 5pm' })
    await waitFor(() => expect(noteBox()).toHaveValue(''))
    expect(toggle(0)).toHaveAttribute('aria-expanded', 'true')
    await waitFor(() => expect(api.callsTo(PROBE)).toHaveLength(2))
  })

  it('disables the box while the add is pending and keeps what was typed meanwhile', async () => {
    const user = userEvent.setup()
    let release: () => void = () => {}
    const gate = new Promise<void>((resolve) => (release = resolve))
    setup({}, async () => {
      await gate
      return inquiryNote()
    })
    await user.click(toggle(0))
    await user.type(noteBox(), 'First')
    await user.click(addButton())

    await waitFor(() => expect(noteBox()).toBeDisabled())
    fireEvent.change(noteBox(), { target: { value: 'First and more' } })
    release()

    await waitFor(() => expect(noteBox()).toBeEnabled())
    expect(noteBox()).toHaveValue('First and more')
  })

  it('moves focus back to the box once the add has finished', async () => {
    const user = userEvent.setup()
    setup()
    await user.click(toggle(0))
    await user.type(noteBox(), 'Hello')
    await user.click(addButton())

    await waitFor(() => expect(noteBox()).toHaveValue(''))
    await waitFor(() => expect(noteBox()).toHaveFocus())
  })

  it('shows the server field error in an alert, keeps the text and refreshes', async () => {
    const user = userEvent.setup()
    const api = setup({}, () => jsonResponse(400, { title: 'Invalid', errors: { text: ['Note must be 1000 characters or fewer.'] } }))
    await waitFor(() => expect(api.callsTo(PROBE)).toHaveLength(1))
    await user.click(toggle(0))
    await user.type(noteBox(), 'Hello')
    await user.click(addButton())

    expect(await screen.findByRole('alert')).toHaveTextContent('Note must be 1000 characters or fewer.')
    expect(noteBox()).toHaveValue('Hello')
    await waitFor(() => expect(api.callsTo(PROBE)).toHaveLength(2))
  })

  it('shows a generic message when the save fails any other way', async () => {
    const user = userEvent.setup()
    setup({}, () => jsonResponse(500, { title: 'Server error' }))
    await user.click(toggle(0))
    await user.type(noteBox(), 'Hello')
    await user.click(addButton())

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not save the note. Please try again.')
  })

  it('allows notes on a Closed inquiry', async () => {
    const user = userEvent.setup()
    setup({ status: 'Closed' })
    await user.click(toggle(0))
    expect(noteBox()).toBeInTheDocument()
  })
})
