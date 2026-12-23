import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { signedIn } from '@/shared/test/auth'
import { supplier } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'

const LIST = 'GET /api/admin/suppliers'
const CREATE = 'POST /api/admin/suppliers'
const UPDATE = 'PUT /api/admin/suppliers/s1'
const URL_ = '/admin/purchasing/suppliers'

type Typist = ReturnType<typeof userEvent.setup>

async function openAdd(user: Typist) {
  await user.click(await screen.findByRole('button', { name: 'Add supplier' }))
  return screen.findByRole('dialog', { name: 'Add a supplier' })
}

describe('SuppliersPage', () => {
  it('shows a loading line, then the suppliers with an Inactive badge', async () => {
    mockApi({
      ...signedIn('Staff'),
      [LIST]: () => [supplier(), supplier({ id: 's2', name: 'Old Traders', contactPerson: null, phone: null, email: null, isActive: false })],
    })

    renderApp(URL_)

    expect(await screen.findByText('Loading suppliers…')).toBeInTheDocument()
    const table = await screen.findByRole('table', { name: 'Suppliers' })
    const [, first, second] = within(table).getAllByRole('row')
    expect(first).toHaveTextContent('Acme Medical Supply')
    expect(first).toHaveTextContent('Ana Cruz')
    expect(first).toHaveTextContent('0917 000 0000')
    expect(first).toHaveTextContent('orders@acme.example')
    expect(within(first).queryByText('Inactive')).not.toBeInTheDocument()
    expect(within(second).getByText('Inactive')).toBeInTheDocument()
  })

  it('says when there are none', async () => {
    mockApi({ ...signedIn('Staff'), [LIST]: () => [] })

    renderApp(URL_)

    expect(await screen.findByText('No suppliers yet.')).toBeInTheDocument()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
  })

  it('says when they cannot be loaded', async () => {
    mockApi({ ...signedIn('Staff'), [LIST]: () => jsonResponse(500, {}) })

    renderApp(URL_)

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load suppliers. Please try again.')
  })

  it('has Orders and Suppliers tabs', async () => {
    mockApi({ ...signedIn('Staff'), [LIST]: () => [] })

    renderApp(URL_)

    const tabs = await screen.findByRole('navigation', { name: 'Purchasing' })
    expect(within(tabs).getByRole('link', { name: 'Orders' })).toHaveAttribute('href', '/admin/purchasing')
    expect(within(tabs).getByRole('link', { name: 'Orders' })).not.toHaveAttribute('aria-current')
    expect(within(tabs).getByRole('link', { name: 'Suppliers' })).toHaveAttribute('aria-current', 'page')
  })

  it('adds a supplier, sends blank fields as null, shows a toast and refreshes', async () => {
    const user = userEvent.setup()
    let rows = [] as ReturnType<typeof supplier>[]
    const api = mockApi({
      ...signedIn('Staff'),
      [LIST]: () => rows,
      [CREATE]: () => {
        rows = [supplier({ name: 'Beta Supply' })]
        return jsonResponse(201, rows[0])
      },
    })
    renderApp(URL_)
    const dialog = await openAdd(user)
    expect(within(dialog).queryByLabelText('Active')).not.toBeInTheDocument()

    await user.type(within(dialog).getByLabelText('Name'), '  Beta Supply ')
    await user.type(within(dialog).getByLabelText('Phone'), '123')
    await user.click(within(dialog).getByRole('button', { name: 'Add supplier' }))

    expect(await screen.findByText('Supplier saved.')).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(await screen.findByRole('table', { name: 'Suppliers' })).toHaveTextContent('Beta Supply')
    expect(api.callsTo(CREATE)[0].body).toEqual({
      name: 'Beta Supply', contactPerson: null, phone: '123', email: null, notes: null, isActive: true,
    })
  })

  it('edits a supplier and can deactivate it', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...signedIn('Staff'),
      [LIST]: () => [supplier()],
      [UPDATE]: () => supplier({ isActive: false }),
    })
    renderApp(URL_)
    const button = await screen.findByRole('button', { name: 'Edit Acme Medical Supply' })
    await user.click(button)
    const dialog = await screen.findByRole('dialog', { name: 'Edit supplier' })
    expect(within(dialog).getByLabelText('Name')).toHaveValue('Acme Medical Supply')
    expect(within(dialog).getByLabelText('Active')).toBeChecked()

    await user.click(within(dialog).getByLabelText('Active'))
    await user.clear(within(dialog).getByLabelText('Contact person'))
    await user.click(within(dialog).getByRole('button', { name: 'Save' }))

    expect(await screen.findByText('Supplier saved.')).toBeInTheDocument()
    expect(api.callsTo(UPDATE)[0].body).toEqual({
      name: 'Acme Medical Supply', contactPerson: null, phone: '0917 000 0000', email: 'orders@acme.example', notes: null, isActive: false,
    })
    await waitFor(() => expect(api.callsTo(LIST)).toHaveLength(2))
  })

  it('shows the server errors under their fields and keeps the dialog open', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Staff'),
      [LIST]: () => [],
      [CREATE]: () =>
        jsonResponse(400, {
          title: 'One or more validation errors occurred.',
          errors: { name: ['A supplier with this name already exists.'], email: ['Email address is not valid.'] },
        }),
    })
    renderApp(URL_)
    const dialog = await openAdd(user)

    await user.click(within(dialog).getByRole('button', { name: 'Add supplier' }))

    expect(await within(dialog).findByText('A supplier with this name already exists.')).toBeInTheDocument()
    expect(within(dialog).getByLabelText('Name')).toHaveAccessibleDescription('A supplier with this name already exists.')
    expect(within(dialog).getByLabelText('Email')).toHaveAccessibleDescription('Email address is not valid.')
    expect(within(dialog).queryByRole('alert')).not.toBeInTheDocument()
  })

  it('shows a message when the save fails', async () => {
    const user = userEvent.setup()
    mockApi({ ...signedIn('Staff'), [LIST]: () => [], [CREATE]: () => jsonResponse(500, {}) })
    renderApp(URL_)
    const dialog = await openAdd(user)

    await user.click(within(dialog).getByRole('button', { name: 'Add supplier' }))

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('Could not save the supplier.')
  })

  it('is closed to a role without purchasing', async () => {
    mockApi({ ...signedIn('Investor') })

    renderApp(URL_)

    expect(await screen.findByRole('heading', { name: /access|allowed|forbidden|permission/i })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Add supplier' })).not.toBeInTheDocument()
  })
})

describe('SuppliersPage sorting', () => {
  it('sorts by the clicked column, with blanks last', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Staff'),
      [LIST]: () => [
        supplier({ id: 's1', name: 'Acme', contactPerson: null }),
        supplier({ id: 's2', name: 'Best', contactPerson: 'zoe' }),
        supplier({ id: 's3', name: 'Care', contactPerson: 'Ana' }),
      ],
    })
    renderApp(URL_)
    const table = await screen.findByRole('table', { name: 'Suppliers' })
    const names = () => within(table).getAllByRole('rowheader').map((cell) => cell.textContent?.trim())
    expect(within(table).getByRole('columnheader', { name: 'Name' })).toHaveAttribute('aria-sort', 'ascending')

    await user.click(within(table).getByRole('button', { name: 'Contact person' }))
    expect(names()).toEqual(['Care', 'Best', 'Acme'])
    await user.click(within(table).getByRole('button', { name: 'Contact person' }))
    expect(names()).toEqual(['Best', 'Care', 'Acme'])
  })
})
