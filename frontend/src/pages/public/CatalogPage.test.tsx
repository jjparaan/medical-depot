import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { catalogCategory, catalogProduct, paged } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'

const PRODUCTS = 'GET /api/catalog/products'

function setup(products = paged([catalogProduct()]), categories = [catalogCategory()]) {
  return mockApi({
    'GET /api/catalog/categories': () => categories,
    [PRODUCTS]: () => products,
  })
}

const lastParams = (api: ReturnType<typeof mockApi>) => api.callsTo(PRODUCTS).slice(-1)[0].url.searchParams

describe('CatalogPage', () => {
  it('lists products with price, prescription badge and stock status', async () => {
    setup(
      paged([
        catalogProduct(),
        catalogProduct({
          id: '00000000-0000-4000-8000-0000000000b2',
          slug: 'amoxicillin',
          name: 'Amoxicillin 500mg Capsule',
          price: 12,
          isPrescriptionOnly: true,
          inStock: false,
        }),
      ]),
    )

    renderApp('/')

    const list = await screen.findByRole('list', { name: 'Products' })
    const items = within(list).getAllByRole('listitem')
    expect(items).toHaveLength(2)
    expect(within(items[0]).getByText('Paracetamol 500mg Tablet')).toBeInTheDocument()
    expect(within(items[0]).getByText(/4\.50/)).toBeInTheDocument()
    expect(within(items[0]).getByText('In stock')).toBeInTheDocument()
    expect(within(items[1]).getByText('Prescription required')).toBeInTheDocument()
    expect(within(items[1]).getByText('Out of stock')).toBeInTheDocument()
    expect(within(items[0]).getByRole('link')).toHaveAttribute('href', '/products/paracetamol-500mg-tablet')
  })

  it('sends the search term to the API', async () => {
    const user = userEvent.setup()
    const api = setup()
    renderApp('/')
    await screen.findByRole('list', { name: 'Products' })

    await user.type(screen.getByLabelText('Search products'), 'cough')
    await user.click(screen.getByRole('button', { name: 'Search' }))

    await waitFor(() => expect(lastParams(api).get('search')).toBe('cough'))
  })

  it('filters by category when a chip is chosen', async () => {
    const user = userEvent.setup()
    const api = setup(paged([catalogProduct()]), [
      catalogCategory(),
      catalogCategory({ id: '00000000-0000-4000-8000-0000000000c2', name: 'First Aid', slug: 'first-aid' }),
    ])
    renderApp('/')

    await user.click(await screen.findByRole('button', { name: 'First Aid' }))

    await waitFor(() => expect(lastParams(api).get('categoryId')).toBe('00000000-0000-4000-8000-0000000000c2'))
    expect(screen.getByRole('button', { name: 'First Aid' })).toHaveAttribute('aria-pressed', 'true')
  })

  it('filters by product type', async () => {
    const user = userEvent.setup()
    const api = setup()
    renderApp('/')

    await user.selectOptions(await screen.findByLabelText('Type'), 'MedicalEquipment')

    await waitFor(() => expect(lastParams(api).get('type')).toBe('MedicalEquipment'))
  })

  it('pages through results', async () => {
    const user = userEvent.setup()
    const api = setup(paged([catalogProduct()], { total: 25, pageSize: 12 }))
    renderApp('/')

    expect(await screen.findByText('Page 1 of 3')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Next' }))

    await waitFor(() => expect(lastParams(api).get('page')).toBe('2'))
    expect(await screen.findByText('Page 2 of 3')).toBeInTheDocument()
  })

  it('reads filters from the URL', async () => {
    const api = setup()

    renderApp('/?q=syrup&category=00000000-0000-4000-8000-0000000000c9&type=Pharmacy&page=2')

    await waitFor(() => expect(api.callsTo(PRODUCTS)).not.toHaveLength(0))
    const params = lastParams(api)
    expect(params.get('search')).toBe('syrup')
    expect(params.get('categoryId')).toBe('00000000-0000-4000-8000-0000000000c9')
    expect(params.get('type')).toBe('Pharmacy')
    expect(params.get('page')).toBe('2')
  })

  it('shows an empty state', async () => {
    setup(paged([]))

    renderApp('/')

    expect(await screen.findByText('No products found.')).toBeInTheDocument()
  })

  it('shows an error when the catalog cannot be loaded', async () => {
    mockApi({
      'GET /api/catalog/categories': () => [],
      [PRODUCTS]: () => jsonResponse(500, {}),
    })

    renderApp('/')

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load products')
  })
})
