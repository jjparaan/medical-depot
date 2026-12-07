import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { catalogProduct } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'

const SLUG = 'paracetamol-500mg-tablet'
const DETAIL = `GET /api/catalog/products/${SLUG}`

describe('ProductDetailPage', () => {
  it('shows the product details', async () => {
    mockApi({ [DETAIL]: () => catalogProduct() })

    renderApp(`/products/${SLUG}`)

    expect(await screen.findByRole('heading', { name: 'Paracetamol 500mg Tablet' })).toBeInTheDocument()
    expect(screen.getByText('Relieves mild pain and fever.')).toBeInTheDocument()
    expect(screen.getByText(/4\.50/)).toBeInTheDocument()
    expect(screen.getByText('In stock')).toBeInTheDocument()
    expect(screen.queryByText(/requires a valid prescription/i)).not.toBeInTheDocument()
  })

  it('warns that prescription-only products need a prescription', async () => {
    mockApi({ [DETAIL]: () => catalogProduct({ isPrescriptionOnly: true }) })

    renderApp(`/products/${SLUG}`)

    expect(await screen.findByText(/requires a valid prescription/i)).toBeInTheDocument()
  })

  it('still allows inquiring about out-of-stock products', async () => {
    mockApi({ [DETAIL]: () => catalogProduct({ inStock: false }) })

    renderApp(`/products/${SLUG}`)

    expect(await screen.findByText(/currently out of stock/i)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Add to inquiry list' })).toBeEnabled()
  })

  it('adds the chosen quantity to the inquiry list and updates the header count', async () => {
    const user = userEvent.setup()
    mockApi({ [DETAIL]: () => catalogProduct() })
    renderApp(`/products/${SLUG}`)

    const quantity = await screen.findByLabelText('Quantity')
    await user.clear(quantity)
    await user.type(quantity, '3')
    await user.click(screen.getByRole('button', { name: 'Add to inquiry list' }))

    expect(await screen.findByText('Added to your inquiry list.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: /^Inquiry list/ })).toHaveTextContent('3')
    expect(JSON.parse(localStorage.getItem('md.inquiry-cart')!)[0]).toMatchObject({ productId: '00000000-0000-4000-8000-0000000000b1', quantity: 3 })
  })

  it('shows "Product not found" for unknown products', async () => {
    mockApi({ [DETAIL]: () => jsonResponse(404, { title: 'Not Found' }) })

    renderApp(`/products/${SLUG}`)

    expect(await screen.findByRole('heading', { name: 'Product not found' })).toBeInTheDocument()
  })
})
