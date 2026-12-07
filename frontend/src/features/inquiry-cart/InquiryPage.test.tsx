import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'

const line = (overrides: Record<string, unknown> = {}) => ({
  productId: '00000000-0000-4000-8000-0000000000b1',
  slug: 'paracetamol',
  name: 'Paracetamol 500mg Tablet',
  price: 4.5,
  isPrescriptionOnly: false,
  quantity: 2,
  ...overrides,
})

const seedCart = (...lines: ReturnType<typeof line>[]) =>
  localStorage.setItem('md.inquiry-cart', JSON.stringify(lines))

async function fillContact(user: ReturnType<typeof userEvent.setup>) {
  await user.type(await screen.findByLabelText('Your name'), '  Maria Santos ')
  await user.type(screen.getByLabelText('Phone number'), '0917 123 4567')
}

describe('InquiryPage', () => {
  it('explains that the list is empty', async () => {
    renderApp('/inquiry')

    expect(await screen.findByText('Your inquiry list is empty.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Browse products' })).toHaveAttribute('href', '/')
  })

  it('lists items, adjusts quantities, removes lines and shows an estimated total', async () => {
    const user = userEvent.setup()
    seedCart(line(), line({ productId: '00000000-0000-4000-8000-0000000000b2', name: 'Vitamin C 500mg', price: 5, quantity: 1 }))
    renderApp('/inquiry')

    const total = await screen.findByRole('region', { name: 'Estimated total' })
    expect(total).toHaveTextContent('14.00') // 2 x 4.50 + 1 x 5.00

    await user.click(screen.getByRole('button', { name: 'Increase quantity of Paracetamol 500mg Tablet' }))
    expect(total).toHaveTextContent('18.50')

    await user.click(screen.getByRole('button', { name: 'Remove Vitamin C 500mg' }))
    expect(screen.queryByText('Vitamin C 500mg')).not.toBeInTheDocument()
    expect(total).toHaveTextContent('13.50')
  })

  it('submits the inquiry, confirms it and empties the list', async () => {
    const user = userEvent.setup()
    seedCart(line(), line({ productId: '00000000-0000-4000-8000-0000000000b2', name: 'Amoxicillin', quantity: 1, isPrescriptionOnly: true }))
    const api = mockApi({ 'POST /api/inquiries': () => ({ id: 'i1', requiresPrescription: true }) })
    renderApp('/inquiry')

    await fillContact(user)
    await user.click(screen.getByRole('button', { name: 'Send inquiry' }))

    expect(await screen.findByRole('heading', { name: 'Inquiry sent' })).toBeInTheDocument()
    expect(screen.getByText(/0917 123 4567/)).toBeInTheDocument()
    expect(screen.getByText(/bring a valid prescription/i)).toBeInTheDocument()
    expect(api.calls[0].body).toEqual({
      customerName: 'Maria Santos',
      phone: '0917 123 4567',
      email: null,
      message: null,
      items: [
        { productId: '00000000-0000-4000-8000-0000000000b1', quantity: 2 },
        { productId: '00000000-0000-4000-8000-0000000000b2', quantity: 1 },
      ],
    })
    expect(JSON.parse(localStorage.getItem('md.inquiry-cart') ?? '[]')).toEqual([])
  })

  it('asks for a name and phone number before calling the API', async () => {
    const user = userEvent.setup()
    seedCart(line())
    const api = mockApi({})
    renderApp('/inquiry')

    await user.click(await screen.findByRole('button', { name: 'Send inquiry' }))

    expect(screen.getByText('Please enter your name.')).toBeInTheDocument()
    expect(screen.getByText('Please enter a phone number we can reach you on.')).toBeInTheDocument()
    expect(api.calls).toHaveLength(0)
  })

  it('links field errors to their inputs for assistive technology', async () => {
    const user = userEvent.setup()
    seedCart(line())
    mockApi({})
    renderApp('/inquiry')

    expect(await screen.findByLabelText('Your name')).toBeValid()
    await user.click(screen.getByRole('button', { name: 'Send inquiry' }))

    const name = screen.getByLabelText('Your name')
    const phone = screen.getByLabelText('Phone number')
    expect(name).toBeInvalid()
    expect(name).toHaveAccessibleDescription('Please enter your name.')
    expect(phone).toBeInvalid()
    expect(phone).toHaveAccessibleDescription('Please enter a phone number we can reach you on.')
    expect(screen.getByLabelText('Email (optional)')).toBeValid()
  })

  it('shows a server field error on the matching input', async () => {
    const user = userEvent.setup()
    seedCart(line())
    mockApi({
      'POST /api/inquiries': () =>
        jsonResponse(400, { title: 'Invalid', errors: { phone: ['Phone is invalid'] } }),
    })
    renderApp('/inquiry')

    await fillContact(user)
    await user.click(screen.getByRole('button', { name: 'Send inquiry' }))

    const phone = screen.getByLabelText('Phone number')
    await waitFor(() => expect(phone).toBeInvalid())
    expect(phone).toHaveAccessibleDescription('Phone is invalid')
    expect(screen.getByLabelText('Your name')).toBeValid()
    expect(screen.getByText('Paracetamol 500mg Tablet')).toBeInTheDocument()
  })

  it('shows server validation errors and keeps the list', async () => {
    const user = userEvent.setup()
    seedCart(line())
    mockApi({
      'POST /api/inquiries': () =>
        jsonResponse(400, { title: 'Invalid', errors: { items: ['One or more products are not available.'] } }),
    })
    renderApp('/inquiry')

    await fillContact(user)
    await user.click(screen.getByRole('button', { name: 'Send inquiry' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('One or more products are not available.')
    expect(screen.getByText('Paracetamol 500mg Tablet')).toBeInTheDocument()
  })

  it('tells the visitor to wait when rate limited', async () => {
    const user = userEvent.setup()
    seedCart(line())
    mockApi({ 'POST /api/inquiries': () => jsonResponse(429, {}) })
    renderApp('/inquiry')

    await fillContact(user)
    await user.click(screen.getByRole('button', { name: 'Send inquiry' }))

    const alert = await screen.findByRole('alert')
    expect(within(alert).getByText(/too many requests/i)).toBeInTheDocument()
  })

  it.each([
    ['an unmapped key', jsonResponse(400, { title: 'Invalid', errors: { request: ['The request is not valid.'] } }), 'The request is not valid.'],
    ['an empty errors object', jsonResponse(400, { title: 'Bad Request', errors: {} }), /could not send your inquiry/i],
    ['a body-less 400', new Response(null, { status: 400 }), /could not send your inquiry/i],
    ['a server error', jsonResponse(500, {}), /could not send your inquiry/i],
  ])('never fails silently on %s', async (_name, response, expected) => {
    const user = userEvent.setup()
    seedCart(line())
    mockApi({ 'POST /api/inquiries': () => response })
    renderApp('/inquiry')

    await fillContact(user)
    await user.click(screen.getByRole('button', { name: 'Send inquiry' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(expected)
    expect(screen.getByText('Paracetamol 500mg Tablet')).toBeInTheDocument()
  })
})
