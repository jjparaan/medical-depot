import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Link, useLocation } from 'react-router-dom'
import { describe, expect, it } from 'vitest'
import { adminCategory, adminProduct, paged } from '@/shared/test/fixtures'
import { signedIn } from '@/shared/test/auth'
import { mockApi } from '@/shared/test/mockApi'
import { renderApp, renderRoute } from '@/shared/test/render'
import { ProductsPage } from './ProductsPage'

const PRODUCTS = 'GET /api/admin/products'

function setup(products = paged([adminProduct()])) {
  return mockApi({
    ...signedIn('Staff'),
    'GET /api/admin/categories': () => [adminCategory(), adminCategory({ id: '00000000-0000-4000-8000-0000000000c2', name: 'First Aid', slug: 'first-aid' })],
    [PRODUCTS]: () => products,
  })
}

const lastParams = (api: ReturnType<typeof mockApi>) => {
  const calls = api.callsTo(PRODUCTS)
  return calls[calls.length - 1].url.searchParams
}

describe('ProductsPage', () => {
  it('lists products with SKU, price, stock and visibility', async () => {
    setup(
      paged([
        adminProduct(),
        adminProduct({ id: '00000000-0000-4000-8000-0000000000a2', sku: 'IBU200', name: 'Ibuprofen 200mg', stockOnHand: 10, reorderLevel: 50, isPublished: false, isPrescriptionOnly: true }),
      ]),
    )

    renderApp('/admin/products')

    const list = await screen.findByRole('list', { name: 'Products' })
    const [healthy, low] = within(list).getAllByRole('listitem')
    expect(within(healthy).getByRole('link', { name: 'Paracetamol 500mg Tablet' })).toHaveAttribute('href', '/admin/products/00000000-0000-4000-8000-0000000000a1')
    expect(within(healthy).getByText(/PCM500/)).toBeInTheDocument()
    expect(within(healthy).getByText('120 in stock')).toBeInTheDocument()
    expect(within(low).getByText('Low stock: 10')).toBeInTheDocument()
    expect(within(low).getByText('Hidden')).toBeInTheDocument()
    expect(within(low).getByText('Rx')).toBeInTheDocument()
  })

  it('links to the new product form', async () => {
    setup()
    renderApp('/admin/products')

    expect(await screen.findByRole('link', { name: 'New product' })).toHaveAttribute('href', '/admin/products/new')
  })

  it('searches, filters by category and by low stock', async () => {
    const user = userEvent.setup()
    const api = setup()
    renderApp('/admin/products')
    await screen.findByRole('list', { name: 'Products' })

    await user.type(screen.getByLabelText('Search products'), 'pcm')
    await waitFor(() => expect(lastParams(api).get('search')).toBe('pcm'))

    await user.selectOptions(screen.getByLabelText('Category'), '00000000-0000-4000-8000-0000000000c2')
    await waitFor(() => expect(lastParams(api).get('categoryId')).toBe('00000000-0000-4000-8000-0000000000c2'))

    await user.click(screen.getByLabelText('Low stock only'))
    await waitFor(() => expect(lastParams(api).get('lowStockOnly')).toBe('true'))
  })

  it('opens on the expiry filter carried by the URL', async () => {
    const api = setup()
    renderApp('/admin/products?expiry=expired')

    await screen.findByRole('list', { name: 'Products' })
    expect(api.callsTo(PRODUCTS)[0].url.searchParams.get('expiry')).toBe('expired')
    expect(screen.getByLabelText('Expiry')).toHaveValue('expired')
    expect(screen.getByRole('option', { name: 'Expired' })).toBeInTheDocument()
  })

  it('opens on the low stock filter carried by the URL', async () => {
    const api = setup()
    renderApp('/admin/products?lowStock=1')

    await screen.findByRole('list', { name: 'Products' })
    expect(api.callsTo(PRODUCTS)[0].url.searchParams.get('lowStockOnly')).toBe('true')
    expect(screen.getByLabelText('Low stock only')).toBeChecked()
  })

  it('ignores an unknown expiry value in the URL', async () => {
    const api = setup()
    renderApp('/admin/products?expiry=whenever')

    await screen.findByRole('list', { name: 'Products' })
    expect(api.callsTo(PRODUCTS)[0].url.searchParams.get('expiry')).toBeNull()
    expect(screen.getByLabelText('Expiry')).toHaveValue('')
  })

  it('requests the chosen expiry filter, writes it to the URL and goes back to page 1', async () => {
    const user = userEvent.setup()
    const api = setup(paged([adminProduct()], { total: 45, pageSize: 20 }))
    function Where() {
      const location = useLocation()
      return <output aria-label="location">{location.pathname + location.search}</output>
    }
    renderRoute(
      <>
        <ProductsPage />
        <Where />
      </>,
      { path: '/admin/products', url: '/admin/products' },
    )
    await screen.findByText('Page 1 of 3')
    await user.click(screen.getByRole('button', { name: 'Next' }))
    await waitFor(() => expect(lastParams(api).get('page')).toBe('2'))

    await user.selectOptions(screen.getByLabelText('Expiry'), 'Expiring soon')

    await waitFor(() => expect(lastParams(api).get('expiry')).toBe('soon'))
    expect(lastParams(api).get('page')).toBe('1')
    expect(screen.getByLabelText('location')).toHaveTextContent('/admin/products?expiry=soon')

    await user.selectOptions(screen.getByLabelText('Expiry'), 'Any')
    // The unfiltered first page is already cached, so no new request is made; the URL and the select show it.
    await waitFor(() => expect(screen.getByLabelText('location')).toHaveTextContent(/^\/admin\/products$/))
    expect(screen.getByLabelText('Expiry')).toHaveValue('')
  })

  it('follows a link to an expiry filter while the page is already open', async () => {
    const user = userEvent.setup()
    const api = setup()
    renderRoute(
      <>
        <Link to="/admin/products?expiry=soon">Expiring lots</Link>
        <ProductsPage />
      </>,
      { path: '/admin/products', url: '/admin/products' },
    )
    await screen.findByRole('list', { name: 'Products' })
    expect(screen.getByLabelText('Expiry')).toHaveValue('')

    await user.click(screen.getByRole('link', { name: 'Expiring lots' }))

    await waitFor(() => expect(lastParams(api).get('expiry')).toBe('soon'))
    expect(screen.getByLabelText('Expiry')).toHaveValue('soon')
  })

  it('pages through results and shows an empty state', async () => {
    const user = userEvent.setup()
    const api = setup(paged([adminProduct()], { total: 45, pageSize: 20 }))
    renderApp('/admin/products')

    expect(await screen.findByText('Page 1 of 3')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Next' }))
    await waitFor(() => expect(lastParams(api).get('page')).toBe('2'))
  })

  it('shows an empty state when nothing matches', async () => {
    setup(paged([]))
    renderApp('/admin/products')

    expect(await screen.findByText('No products found.')).toBeInTheDocument()
  })

  it('is not available to investors', async () => {
    mockApi({ ...signedIn('Investor') })
    renderApp('/admin/products')

    expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeInTheDocument()
  })
})

describe('ProductsPage sorting', () => {
  it('asks the server for the chosen order and goes back to page 1; by name it sends nothing', async () => {
    const user = userEvent.setup()
    const api = setup(paged([adminProduct()], { total: 45, pageSize: 20 }))
    renderApp('/admin/products')
    await user.click(await screen.findByRole('button', { name: 'Next' }))
    await waitFor(() => expect(lastParams(api).get('page')).toBe('2'))
    expect(lastParams(api).has('sort')).toBe(false)
    expect(screen.getByLabelText('Sort by')).toHaveDisplayValue('Name, ascending')

    await user.selectOptions(screen.getByLabelText('Sort by'), 'Stock on hand, descending')

    await waitFor(() => expect(lastParams(api).get('sort')).toBe('stock'))
    expect(lastParams(api).get('dir')).toBe('desc')
    expect(lastParams(api).get('page')).toBe('1')
  })
})
