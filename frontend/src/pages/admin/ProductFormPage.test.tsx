import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { adminCategory, adminProduct } from '../../test/fixtures'
import { signedIn } from '../../test/auth'
import { jsonResponse, mockApi } from '../../test/mockApi'
import type { MockRequest } from '../../test/mockApi'
import { renderApp } from '../../test/render'

function setup(extra: Record<string, (request: MockRequest) => unknown> = {}, categories = [adminCategory()]) {
  return mockApi({
    ...signedIn('Staff'),
    'GET /api/admin/categories': () => categories,
    // Stock history is rendered on the edit page (Task 16); harmless before that.
    'GET /api/admin/products/a1/stock-movements': () => [],
    'GET /api/admin/products/new1/stock-movements': () => [],
    ...extra,
  })
}

async function fillBasics(user: ReturnType<typeof userEvent.setup>) {
  await user.type(await screen.findByLabelText('SKU'), 'pcm500')
  await user.type(screen.getByLabelText('Name'), 'Paracetamol 500mg Tablet')
  await screen.findByRole('option', { name: 'Pain Relief' }) // categories load asynchronously
  await user.selectOptions(screen.getByLabelText('Category'), 'c1')
  await user.type(screen.getByLabelText('Retail price (PHP)'), '4.5')
  await user.type(screen.getByLabelText('Cost price (PHP)'), '2.8')
  await user.clear(screen.getByLabelText('Reorder level'))
  await user.type(screen.getByLabelText('Reorder level'), '50')
}

describe('ProductFormPage - new product', () => {
  it('creates a product (unpublished by default) and opens it for editing', async () => {
    const user = userEvent.setup()
    const api = setup({
      'POST /api/admin/products': () => adminProduct({ id: 'new1' }),
      'GET /api/admin/products/new1': () => adminProduct({ id: 'new1' }),
    })
    renderApp('/admin/products/new')

    await fillBasics(user)
    await user.click(screen.getByRole('button', { name: 'Save product' }))

    expect(await screen.findByText('Product created.')).toBeInTheDocument()
    expect(api.callsTo('POST /api/admin/products')[0].body).toEqual({
      sku: 'pcm500',
      name: 'Paracetamol 500mg Tablet',
      genericName: null,
      manufacturer: null,
      description: null,
      categoryId: 'c1',
      productType: 'Pharmacy',
      price: 4.5,
      costPrice: 2.8,
      isPrescriptionOnly: false,
      isPublished: false,
      imageUrl: null,
      reorderLevel: 50,
    })
  })

  it('sends the prescription and published flags when ticked', async () => {
    const user = userEvent.setup()
    const api = setup({
      'POST /api/admin/products': () => adminProduct({ id: 'new1' }),
      'GET /api/admin/products/new1': () => adminProduct({ id: 'new1' }),
    })
    renderApp('/admin/products/new')

    await fillBasics(user)
    await user.click(screen.getByLabelText('Prescription only'))
    await user.click(screen.getByLabelText('Published (visible in the shop)'))
    await user.click(screen.getByRole('button', { name: 'Save product' }))

    await waitFor(() => expect(api.callsTo('POST /api/admin/products')).toHaveLength(1))
    expect(api.callsTo('POST /api/admin/products')[0].body).toMatchObject({ isPrescriptionOnly: true, isPublished: true })
  })

  it('shows server validation errors next to the field and stays on the page', async () => {
    const user = userEvent.setup()
    setup({
      'POST /api/admin/products': () =>
        jsonResponse(400, { title: 'Invalid', errors: { sku: ['SKU already exists.'] } }),
    })
    renderApp('/admin/products/new')

    await fillBasics(user)
    await user.click(screen.getByRole('button', { name: 'Save product' }))

    expect(await screen.findByText('SKU already exists.')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'New product' })).toBeInTheDocument()
  })

  it('only allows prescription-only for pharmacy products', async () => {
    const user = userEvent.setup()
    setup()
    renderApp('/admin/products/new')

    await user.click(await screen.findByLabelText('Prescription only'))
    expect(screen.getByLabelText('Prescription only')).toBeChecked()

    await user.selectOptions(screen.getByLabelText('Product type'), 'MedicalEquipment')

    expect(screen.getByLabelText('Prescription only')).toBeDisabled()
    expect(screen.getByLabelText('Prescription only')).not.toBeChecked()
  })

  it('adds a category inline and selects it', async () => {
    const user = userEvent.setup()
    const categories = [adminCategory()]
    const api = setup(
      {
        'POST /api/admin/categories': (request) => {
          const created = adminCategory({ id: 'c9', name: (request.body as { name: string }).name, slug: 'vitamins' })
          categories.push(created)
          return created
        },
      },
      categories,
    )
    renderApp('/admin/products/new')

    await user.type(await screen.findByLabelText('New category'), 'Vitamins')
    await user.click(screen.getByRole('button', { name: 'Add category' }))

    await waitFor(() => expect(screen.getByLabelText('Category')).toHaveValue('c9'))
    expect(api.callsTo('POST /api/admin/categories')[0].body).toEqual({ name: 'Vitamins' })
  })
})

describe('ProductFormPage - edit product', () => {
  it('loads the product, saves changes with PUT and confirms', async () => {
    const user = userEvent.setup()
    const api = setup({
      'GET /api/admin/products/a1': () => adminProduct({ description: 'Pain relief' }),
      'PUT /api/admin/products/a1': () => adminProduct({ name: 'Paracetamol Forte' }),
    })
    renderApp('/admin/products/a1')

    const name = await screen.findByLabelText('Name')
    expect(name).toHaveValue('Paracetamol 500mg Tablet')
    expect(screen.getByLabelText('SKU')).toHaveValue('PCM500')
    expect(screen.getByLabelText('Description')).toHaveValue('Pain relief')
    expect(screen.getByLabelText('Published (visible in the shop)')).toBeChecked()

    await user.clear(name)
    await user.type(name, 'Paracetamol Forte')
    await user.click(screen.getByRole('button', { name: 'Save product' }))

    expect(await screen.findByText('Saved.')).toBeInTheDocument()
    expect(api.callsTo('PUT /api/admin/products/a1')[0].body).toMatchObject({
      name: 'Paracetamol Forte',
      sku: 'PCM500',
      description: 'Pain relief',
      price: 4.5,
      costPrice: 2.8,
    })
  })

  it('shows a message when the product does not exist', async () => {
    setup({ 'GET /api/admin/products/zzz': () => jsonResponse(404, {}) })
    renderApp('/admin/products/zzz')

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load this product')
  })
})
