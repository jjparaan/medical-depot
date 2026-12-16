import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { catalogCategory, catalogProduct, paged } from '@/shared/test/fixtures'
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

  describe('going back to the list', () => {
    const LIST_URL = '/?q=syrup&category=00000000-0000-4000-8000-0000000000c9&type=Pharmacy&page=2'

    function setupShop() {
      return mockApi({
        'GET /api/catalog/categories': () => [catalogCategory({ id: '00000000-0000-4000-8000-0000000000c9', name: 'Cold & flu' })],
        'GET /api/catalog/products': () => paged([catalogProduct()], { page: 2 }),
        [DETAIL]: () => catalogProduct(),
      })
    }

    it('offers a direct visitor only "All products"', async () => {
      mockApi({ [DETAIL]: () => catalogProduct() })

      renderApp(`/products/${SLUG}`)

      expect(await screen.findByRole('link', { name: /All products/ })).toHaveAttribute('href', '/')
      expect(screen.queryByRole('link', { name: /Back to results/ })).not.toBeInTheDocument()
    })

    it('goes back to the same search, category, type and page, and keeps the product URL clean', async () => {
      const user = userEvent.setup()
      setupShop()
      renderApp(LIST_URL)

      await user.click(await screen.findByRole('link', { name: /Paracetamol 500mg Tablet/ }))
      const back = await screen.findByRole('link', { name: /Back to results/ })
      expect(back).toHaveAttribute('href', '/?q=syrup&category=00000000-0000-4000-8000-0000000000c9&type=Pharmacy&page=2')

      await user.click(back)

      expect(await screen.findByRole('list', { name: 'Products' })).toBeInTheDocument()
      expect(screen.getByLabelText('Type')).toHaveValue('Pharmacy')
      expect(screen.getByRole('button', { name: 'Cold & flu' })).toHaveAttribute('aria-pressed', 'true')
    })

    it('"All products" clears the filters', async () => {
      const user = userEvent.setup()
      setupShop()
      renderApp(LIST_URL)

      await user.click(await screen.findByRole('link', { name: /Paracetamol 500mg Tablet/ }))
      const all = await screen.findByRole('link', { name: 'All products' })
      expect(all).toHaveAttribute('href', '/')

      await user.click(all)

      expect(await screen.findByRole('list', { name: 'Products' })).toBeInTheDocument()
      expect(screen.getByLabelText('Type')).toHaveValue('')
      expect(screen.getByRole('button', { name: 'All' })).toHaveAttribute('aria-pressed', 'true')
    })

    it('offers no "Back to results" after an unfiltered list', async () => {
      const user = userEvent.setup()
      setupShop()
      renderApp('/')

      await user.click(await screen.findByRole('link', { name: /Paracetamol 500mg Tablet/ }))

      expect(await screen.findByRole('link', { name: /All products/ })).toBeInTheDocument()
      expect(screen.queryByRole('link', { name: /Back to results/ })).not.toBeInTheDocument()
    })
  })
})
