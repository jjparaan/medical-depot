import { onlineManager } from '@tanstack/react-query'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { signedIn } from '@/shared/test/auth'
import { sale, saleDraft, storeInfo } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import type { MockRequest } from '@/shared/test/mockApi'
import { renderRoute } from '@/shared/test/render'
import { MarkSoldModal } from './MarkSoldModal'

const DRAFT = 'GET /api/admin/inquiries/i1/sale-draft'
const RECORD = 'POST /api/admin/inquiries/i1/sale'
const STORE = 'GET /api/admin/sales/store-info'

type User = ReturnType<typeof userEvent.setup>

function setup(post: (request: MockRequest) => unknown = () => sale()) {
  const onClose = vi.fn()
  const api = mockApi({ ...signedIn('Staff'), [DRAFT]: () => saleDraft(), [STORE]: () => storeInfo(), [RECORD]: post })
  renderRoute(<MarkSoldModal inquiryId="i1" customerName="Maria Santos" onClose={onClose} />)
  return { onClose, api }
}

const row = (product: string) => screen.getByRole('group', { name: product })
const quantity = (product: string) => screen.getByLabelText(`Quantity for ${product}`)
const price = (product: string) => screen.getByLabelText(`Unit price for ${product}`)
const recordButton = () => screen.getByRole('button', { name: 'Record sale' })

const method = (name: string) => screen.getByRole('radio', { name })

/** Waits for the draft, then says it was paid in cash. */
async function open(user: User = userEvent.setup()) {
  await screen.findByRole('group', { name: 'Digital BP Monitor' })
  await user.click(method('Cash'))
}

async function enter(user: User, input: HTMLElement, text: string) {
  await user.clear(input)
  if (text) await user.type(input, text)
}

afterEach(() => onlineManager.setOnline(true))

describe('MarkSoldModal', () => {
  it('fails at once when offline instead of recording the sale later', async () => {
    const user = userEvent.setup()
    const { api } = setup(() => {
      throw new TypeError('Failed to fetch')
    })
    await open()
    onlineManager.setOnline(false)

    await user.click(recordButton())

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not record the sale. Please try again.')
    expect(api.callsTo(RECORD)).toHaveLength(1)
  })

  it('prefills each row with the asked quantity and the current price and shows the totals, never a cost', async () => {
    setup()
    await open()

    expect(screen.getByRole('dialog', { name: 'Mark as sold: Maria Santos' })).toBeInTheDocument()
    expect(quantity('Digital BP Monitor')).toHaveValue('1')
    expect(price('Digital BP Monitor')).toHaveValue('1200.00')
    expect(quantity('Amoxicillin 500mg')).toHaveValue('2')
    expect(price('Amoxicillin 500mg')).toHaveValue('12.50')
    expect(within(row('Digital BP Monitor')).getByText('₱1,200.00')).toBeInTheDocument()
    expect(within(row('Amoxicillin 500mg')).getByText('₱25.00')).toBeInTheDocument()
    expect(screen.getByText('Total ₱1,225.00')).toBeInTheDocument()
    expect(screen.queryByText(/cost/i)).not.toBeInTheDocument()
  })

  it('updates a row total and the overall total when a quantity and a price change', async () => {
    const user = userEvent.setup()
    setup()
    await open()

    await enter(user, quantity('Digital BP Monitor'), '2')
    await enter(user, price('Amoxicillin 500mg'), '10')

    expect(within(row('Digital BP Monitor')).getByText('₱2,400.00')).toBeInTheDocument()
    expect(within(row('Amoxicillin 500mg')).getByText('₱20.00')).toBeInTheDocument()
    expect(screen.getByText('Total ₱2,420.00')).toBeInTheDocument()
  })

  it('warns per row when the quantity is above the stock on hand, without blocking the sale', async () => {
    const user = userEvent.setup()
    setup()
    await open()

    // The draft asks for 2 of a product with 1 on hand.
    expect(within(row('Amoxicillin 500mg')).getByText('Only 1 on hand.')).toBeInTheDocument()
    expect(within(row('Digital BP Monitor')).queryByText(/on hand/)).not.toBeInTheDocument()
    expect(recordButton()).toBeEnabled()

    await enter(user, quantity('Digital BP Monitor'), '6')
    expect(within(row('Digital BP Monitor')).getByText('Only 5 on hand.')).toBeInTheDocument()
    expect(recordButton()).toBeEnabled()

    await enter(user, quantity('Digital BP Monitor'), '5')
    expect(within(row('Digital BP Monitor')).queryByText(/on hand/)).not.toBeInTheDocument()
  })

  it('disables Record sale when every quantity is 0', async () => {
    const user = userEvent.setup()
    setup()
    await open()

    await enter(user, quantity('Digital BP Monitor'), '0')
    expect(recordButton()).toBeEnabled()
    await enter(user, quantity('Amoxicillin 500mg'), '0')

    expect(recordButton()).toBeDisabled()
    expect(screen.getByText('Total ₱0.00')).toBeInTheDocument()
  })

  it.each([
    ['a negative quantity', 'quantity', '-1', 'Enter a whole number from 0 to 999.'],
    ['a decimal quantity', 'quantity', '1.5', 'Enter a whole number from 0 to 999.'],
    ['a quantity above the limit', 'quantity', '1000', 'Enter a whole number from 0 to 999.'],
    ['a negative price', 'price', '-5', 'Enter a price of 0 or more with at most 2 decimals.'],
    ['a three-decimal price', 'price', '1.234', 'Enter a price of 0 or more with at most 2 decimals.'],
  ])('shows an inline message and disables Record sale for %s', async (_name, which, text, message) => {
    const user = userEvent.setup()
    setup()
    await open()

    const input = which === 'quantity' ? quantity('Digital BP Monitor') : price('Digital BP Monitor')
    await enter(user, input, text)

    expect(within(row('Digital BP Monitor')).getByText(message)).toBeInTheDocument()
    expect(input).toHaveAttribute('aria-invalid', 'true')
    expect(recordButton()).toBeDisabled()

    await enter(user, input, which === 'quantity' ? '1' : '10')
    expect(within(row('Digital BP Monitor')).queryByText(message)).not.toBeInTheDocument()
    expect(recordButton()).toBeEnabled()
  })

  it('posts every row, zero quantities included, as numbers, then closes', async () => {
    const user = userEvent.setup()
    const { onClose, api } = setup()
    await open()

    await enter(user, quantity('Amoxicillin 500mg'), '0')
    await enter(user, price('Digital BP Monitor'), '1150.5')
    await user.click(recordButton())

    await waitFor(() => expect(onClose).toHaveBeenCalledTimes(1))
    const posts = api.callsTo(RECORD)
    expect(posts).toHaveLength(1)
    expect(posts[0].body).toEqual({
      lines: [
        { inquiryItemId: 'ii1', quantity: 1, unitPrice: 1150.5 },
        { inquiryItemId: 'ii2', quantity: 0, unitPrice: 12.5 },
      ],
      paymentMethod: 'Cash',
    })
  })

  it('shows 400 field errors on their own rows', async () => {
    const user = userEvent.setup()
    const { onClose } = setup(() =>
      jsonResponse(400, {
        title: 'Validation failed',
        errors: { 'lines[1].quantity': ['Quantity cannot be negative.'], 'lines[0].unitPrice': ['Price is too high.'] },
      }),
    )
    await open()

    await user.click(recordButton())

    expect(await within(row('Amoxicillin 500mg')).findByText('Quantity cannot be negative.')).toBeInTheDocument()
    expect(within(row('Digital BP Monitor')).getByText('Price is too high.')).toBeInTheDocument()
    expect(within(row('Digital BP Monitor')).queryByText('Quantity cannot be negative.')).not.toBeInTheDocument()
    expect(quantity('Amoxicillin 500mg')).toHaveAttribute('aria-invalid', 'true')
    expect(price('Digital BP Monitor')).toHaveAttribute('aria-invalid', 'true')
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(onClose).not.toHaveBeenCalled()
  })

  it('shows a 400 on the lines as a form-level alert', async () => {
    const user = userEvent.setup()
    setup(() => jsonResponse(400, { title: 'Validation failed', errors: { lines: ['At least one line must be sold.'] } }))
    await open()

    await user.click(recordButton())

    expect(await screen.findByRole('alert')).toHaveTextContent('At least one line must be sold.')
  })

  it('shows a 409 sentence in a form-level alert and keeps the dialog open with the inputs unchanged', async () => {
    const user = userEvent.setup()
    const { onClose } = setup(() => jsonResponse(409, { title: 'Not enough stock for Amoxicillin 500mg. On hand: 1.' }))
    await open()

    await enter(user, quantity('Digital BP Monitor'), '3')
    await user.click(recordButton())

    expect(await screen.findByRole('alert')).toHaveTextContent('Not enough stock for Amoxicillin 500mg. On hand: 1.')
    expect(onClose).not.toHaveBeenCalled()
    expect(screen.getByRole('dialog')).toBeInTheDocument()
    expect(quantity('Digital BP Monitor')).toHaveValue('3')
    expect(quantity('Amoxicillin 500mg')).toHaveValue('2')
    expect(price('Amoxicillin 500mg')).toHaveValue('12.50')
    expect(recordButton()).toBeEnabled()
  })

  it('refetches admin data after a 409 so a stale row can refresh', async () => {
    const user = userEvent.setup()
    const { api } = setup(() => jsonResponse(409, { title: 'This inquiry has already been sold.' }))
    await open()
    expect(api.callsTo(DRAFT)).toHaveLength(1)

    await user.click(recordButton())

    await screen.findByRole('alert')
    await waitFor(() => expect(api.callsTo(DRAFT)).toHaveLength(2))
  })

  it('clears the form-level alert once an input is edited', async () => {
    const user = userEvent.setup()
    setup(() => jsonResponse(409, { title: 'Not enough stock for Amoxicillin 500mg. On hand: 1.' }))
    await open()
    await user.click(recordButton())
    await screen.findByRole('alert')

    await enter(user, price('Digital BP Monitor'), '1100')

    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('shows an alert when the draft cannot be loaded, and Cancel closes', async () => {
    const user = userEvent.setup()
    const onClose = vi.fn()
    mockApi({ ...signedIn('Staff'), [DRAFT]: () => jsonResponse(500, { title: 'Boom' }) })
    renderRoute(<MarkSoldModal inquiryId="i1" customerName="Maria Santos" onClose={onClose} />)

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load the sale details.')
    expect(screen.queryByRole('button', { name: 'Record sale' })).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Cancel' }))
    expect(onClose).toHaveBeenCalledTimes(1)
  })

  it('closes on Escape and on Cancel', async () => {
    const user = userEvent.setup()
    const { onClose } = setup()
    await open()

    await user.keyboard('{Escape}')
    expect(onClose).toHaveBeenCalledTimes(1)

    await user.click(screen.getByRole('button', { name: 'Cancel' }))
    expect(onClose).toHaveBeenCalledTimes(2)
  })
})

describe('MarkSoldModal, senior/PWD discount', () => {
  it('previews the discount, prefills the customer name and sends the claim', async () => {
    const user = userEvent.setup()
    const { api, onClose } = setup()
    await open()
    await waitFor(() => expect(screen.getByLabelText('Discount')).toBeEnabled())

    await user.selectOptions(screen.getByLabelText('Discount'), 'Pwd')

    expect(screen.getByLabelText('Name on ID')).toHaveValue('Maria Santos')
    expect(row('Digital BP Monitor')).toHaveTextContent('No discount')
    // 2 x 12.50 = 25.00: base 22.32, discount 4.46, amount 17.86
    expect(row('Amoxicillin 500mg')).toHaveTextContent('VAT removed ₱2.68 · Discount ₱4.46 · Amount ₱17.86')
    expect(screen.getByLabelText('Sale total')).toHaveTextContent('To pay₱1,217.86')
    await enter(user, price('Amoxicillin 500mg'), '12')
    expect(
      within(row('Amoxicillin 500mg')).getByText(
        'This price is already marked down. Give the larger of the two discounts, not both.',
      ),
    ).toBeInTheDocument()

    await user.click(recordButton())
    expect(screen.getByLabelText('ID number')).toHaveAccessibleDescription('Enter the ID number.')
    expect(api.callsTo(RECORD)).toHaveLength(0)
    await user.type(screen.getByLabelText('ID number'), 'PWD-1')
    await user.click(recordButton())

    await waitFor(() => expect(onClose).toHaveBeenCalled())
    expect(api.callsTo(RECORD)[0].body).toMatchObject({ discount: { type: 'Pwd', name: 'Maria Santos', idNumber: 'PWD-1' } })
  })

  it('warns when the sale was recorded at another amount than the one previewed', async () => {
    const user = userEvent.setup()
    // The store stopped being VAT-registered, or a product lost the discount, after the dialog read it.
    const { onClose } = setup(() => sale({ total: 1225 }))
    await open()
    await waitFor(() => expect(screen.getByLabelText('Discount')).toBeEnabled())
    await user.selectOptions(screen.getByLabelText('Discount'), 'Pwd')
    await user.type(screen.getByLabelText('ID number'), 'PWD-1')

    await user.click(recordButton())

    expect(
      await screen.findByText('Sale recorded, but the amount to pay is ₱1,225.00, not ₱1,217.86: the discount settings changed.'),
    ).toBeInTheDocument()
    expect(screen.queryByText('Sale recorded.')).not.toBeInTheDocument()
    await waitFor(() => expect(onClose).toHaveBeenCalled())
  })

  it('reads the draft again when the server says none of the products gets the discount', async () => {
    const user = userEvent.setup()
    let refused = false
    const stale = saleDraft()
    mockApi({
      ...signedIn('Staff'),
      [DRAFT]: () => (refused ? saleDraft({ items: stale.items.map((item) => ({ ...item, discountEligible: false })) }) : stale),
      [STORE]: () => storeInfo(),
      [RECORD]: () => {
        refused = true
        return jsonResponse(400, { errors: { 'discount.type': ['None of these products gets the discount.'] } })
      },
    })
    renderRoute(<MarkSoldModal inquiryId="i1" customerName="Maria Santos" onClose={() => {}} />)
    await open()
    await waitFor(() => expect(screen.getByLabelText('Discount')).toBeEnabled())
    await user.selectOptions(screen.getByLabelText('Discount'), 'Senior')
    await user.type(screen.getByLabelText('ID number'), 'SC-1')

    await user.click(recordButton())

    await waitFor(() => expect(row('Amoxicillin 500mg')).toHaveTextContent('No discount'))
    expect(screen.getByLabelText('Sale total')).toHaveTextContent('To pay₱1,225.00')
    expect(screen.getByLabelText('Discount')).toHaveAccessibleDescription('None of these products gets the discount.')
  })

  it('puts the server discount errors on the discount fields', async () => {
    const user = userEvent.setup()
    setup(() =>
      jsonResponse(400, { title: 'Validation failed', errors: { 'discount.type': ['None of these products gets the discount.'] } }),
    )
    await open()
    await waitFor(() => expect(screen.getByLabelText('Discount')).toBeEnabled())
    await user.selectOptions(screen.getByLabelText('Discount'), 'Senior')
    await user.type(screen.getByLabelText('ID number'), 'SC-1')

    await user.click(recordButton())

    await waitFor(() =>
      expect(screen.getByLabelText('Discount')).toHaveAccessibleDescription('None of these products gets the discount.'),
    )
  })
})

describe('MarkSoldModal, payment', () => {
  it('preselects nothing, and asks how it was paid before sending', async () => {
    const user = userEvent.setup()
    const { api } = setup()
    await screen.findByRole('group', { name: 'Digital BP Monitor' })
    expect(method('Cash')).not.toBeChecked()

    await user.click(recordButton())

    expect(method('Cash')).toHaveAccessibleDescription('Choose how it was paid.')
    expect(method('Cash')).toHaveFocus()
    expect(api.callsTo(RECORD)).toHaveLength(0)
  })

  it('shows the change and sends the method and reference', async () => {
    const user = userEvent.setup()
    const { api } = setup()
    await open(user)
    await user.type(screen.getByLabelText('Cash received (optional)'), '1300')
    expect(screen.getByRole('status')).toHaveTextContent('Change ₱75.00')

    await user.click(method('Bank transfer'))
    await user.type(screen.getByLabelText('Reference number (optional)'), 'BT-9')
    await user.click(recordButton())

    await waitFor(() => expect(api.callsTo(RECORD)).toHaveLength(1))
    expect(api.callsTo(RECORD)[0].body).toMatchObject({ paymentMethod: 'BankTransfer', paymentReference: 'BT-9' })
  })

  it('works out no change while a row is not valid or nothing is sold', async () => {
    const user = userEvent.setup()
    setup()
    await open(user)
    await user.type(screen.getByLabelText('Cash received (optional)'), '100000')
    expect(screen.getByRole('status')).toHaveTextContent('Change')

    await enter(user, quantity('Digital BP Monitor'), '1.5')
    expect(screen.getByRole('status')).toBeEmptyDOMElement()

    for (const input of screen.getAllByLabelText(/^Quantity for /)) await enter(user, input, '0')
    expect(screen.getByRole('status')).toBeEmptyDOMElement()
  })

  it('keeps the alert while cash received is typed', async () => {
    const user = userEvent.setup()
    setup(() => jsonResponse(409, { title: 'This inquiry is already sold.' }))
    await open(user)
    await user.click(recordButton())
    expect(await screen.findByRole('alert')).toHaveTextContent('This inquiry is already sold.')

    await user.type(screen.getByLabelText('Cash received (optional)'), '50')

    expect(screen.getByRole('alert')).toHaveTextContent('This inquiry is already sold.')
  })

  it('shows a server error on the method', async () => {
    const user = userEvent.setup()
    setup(() => jsonResponse(400, { errors: { paymentMethod: ['Choose how it was paid.'] } }))
    await open(user)

    await user.click(recordButton())

    await waitFor(() => expect(method('Cash')).toHaveAccessibleDescription('Choose how it was paid.'))
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })
})
