import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { catalogProduct } from '@/shared/test/fixtures'
import { InquiryCartProvider, useInquiryCart } from './InquiryCartContext'

const STORAGE_KEY = 'md.inquiry-cart'

function Probe() {
  const cart = useInquiryCart()
  const product = catalogProduct()
  return (
    <div>
      <output aria-label="count">{cart.count}</output>
      <output aria-label="lines">{JSON.stringify(cart.lines)}</output>
      <button onClick={() => cart.add(product, 2)}>add 2</button>
      <button onClick={() => cart.add(product, 998)}>add 998</button>
      <button onClick={() => cart.setQuantity(product.id, 5000)}>set 5000</button>
      <button onClick={() => cart.setQuantity(product.id, 0)}>set 0</button>
    </div>
  )
}

const renderCart = () =>
  render(
    <InquiryCartProvider>
      <Probe />
    </InquiryCartProvider>,
  )

const goodLine = (overrides: Record<string, unknown> = {}) => ({
  productId: '00000000-0000-4000-8000-0000000000b1',
  slug: 'paracetamol',
  name: 'Paracetamol 500mg Tablet',
  price: 4.5,
  isPrescriptionOnly: false,
  quantity: 2,
  ...overrides,
})

const lines = () => JSON.parse(screen.getByLabelText('lines').textContent!) as Record<string, unknown>[]

describe('InquiryCartContext hydration', () => {
  it.each([
    ['invalid JSON', '{not json'],
    ['a non-array value', '{"productId":"00000000-0000-4000-8000-0000000000b1"}'],
    ['null entries', '[null]'],
    ['number entries', '[1]'],
    ['empty objects', '[{}]'],
    ['a missing price', JSON.stringify([goodLine({ price: undefined })])],
    ['a non-finite price', '[{"productId":"00000000-0000-4000-8000-0000000000b1","slug":"s","name":"n","price":null,"isPrescriptionOnly":false,"quantity":1}]'],
    ['a non-boolean prescription flag', JSON.stringify([goodLine({ isPrescriptionOnly: 'no' })])],
    ['a string quantity', JSON.stringify([goodLine({ quantity: '5' })])],
  ])('starts with an empty cart for %s', (_name, stored) => {
    localStorage.setItem(STORAGE_KEY, stored)

    renderCart()

    expect(screen.getByLabelText('count')).toHaveTextContent('0')
    expect(lines()).toEqual([])
  })

  it('keeps valid lines and drops invalid ones', () => {
    localStorage.setItem(STORAGE_KEY, JSON.stringify([null, goodLine(), { productId: 7 }]))

    renderCart()

    expect(lines()).toHaveLength(1)
    expect(lines()[0]).toMatchObject({ productId: '00000000-0000-4000-8000-0000000000b1', quantity: 2 })
  })

  it('clamps stored quantities to whole numbers between 1 and 999', () => {
    localStorage.setItem(
      STORAGE_KEY,
      JSON.stringify([
        goodLine({ productId: 'a', quantity: 5000 }),
        goodLine({ productId: 'b', quantity: -3 }),
        goodLine({ productId: 'c', quantity: 2.7 }),
      ]),
    )

    renderCart()

    expect(lines().map((l) => l.quantity)).toEqual([999, 1, 2])
  })

  it('removes duplicate product ids, keeping the first', () => {
    localStorage.setItem(STORAGE_KEY, JSON.stringify([goodLine({ quantity: 2 }), goodLine({ quantity: 9 })]))

    renderCart()

    expect(lines()).toHaveLength(1)
    expect(lines()[0].quantity).toBe(2)
  })
})

describe('InquiryCartContext actions', () => {
  it('merges the same product into one line and sums the quantities', async () => {
    const user = userEvent.setup()
    renderCart()

    await user.click(screen.getByRole('button', { name: 'add 2' }))
    await user.click(screen.getByRole('button', { name: 'add 2' }))

    expect(lines()).toHaveLength(1)
    expect(lines()[0].quantity).toBe(4)
    expect(screen.getByLabelText('count')).toHaveTextContent('4')
  })

  it('clamps quantities to a maximum of 999', async () => {
    const user = userEvent.setup()
    renderCart()

    await user.click(screen.getByRole('button', { name: 'add 998' }))
    await user.click(screen.getByRole('button', { name: 'add 998' }))
    expect(lines()[0].quantity).toBe(999)

    await user.click(screen.getByRole('button', { name: 'set 5000' }))
    expect(lines()[0].quantity).toBe(999)
  })

  it('clamps quantities to a minimum of 1', async () => {
    const user = userEvent.setup()
    renderCart()

    await user.click(screen.getByRole('button', { name: 'add 2' }))
    await user.click(screen.getByRole('button', { name: 'set 0' }))

    expect(lines()[0].quantity).toBe(1)
  })
})
