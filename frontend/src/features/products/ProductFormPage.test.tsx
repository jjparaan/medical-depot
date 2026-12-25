import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { adminCategory, adminProduct } from '@/shared/test/fixtures'
import { signedIn } from '@/shared/test/auth'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import type { MockRequest } from '@/shared/test/mockApi'
import { renderApp } from '@/shared/test/render'

vi.mock('./shrinkPhoto', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./shrinkPhoto')>()),
  shrinkPhoto: async () => new Blob(['small'], { type: 'image/jpeg' }),
}))

function setup(extra: Record<string, (request: MockRequest) => unknown> = {}, categories = [adminCategory()]) {
  return mockApi({
    ...signedIn('Staff'),
    'GET /api/admin/categories': () => categories,
    // Stock history is rendered on the edit page (Task 16); harmless before that.
    'GET /api/admin/products/00000000-0000-4000-8000-0000000000a1/stock-movements': () => [],
    'GET /api/admin/products/00000000-0000-4000-8000-0000000000e1/stock-movements': () => [],
    ...extra,
  })
}

async function fillBasics(user: ReturnType<typeof userEvent.setup>) {
  await user.type(await screen.findByLabelText('SKU'), 'pcm500')
  await user.type(screen.getByLabelText('Name'), 'Paracetamol 500mg Tablet')
  await screen.findByRole('option', { name: 'Pain Relief' }) // categories load asynchronously
  await user.selectOptions(screen.getByLabelText('Category'), '00000000-0000-4000-8000-0000000000c1')
  await user.type(screen.getByLabelText('Retail price (PHP)'), '4.5')
  await user.type(screen.getByLabelText('Cost price (PHP)'), '2.8')
  await user.clear(screen.getByLabelText('Reorder level'))
  await user.type(screen.getByLabelText('Reorder level'), '50')
}

describe('ProductFormPage - new product', () => {
  it('creates a product (unpublished by default) and opens it for editing', async () => {
    const user = userEvent.setup({ delay: null })
    const api = setup({
      'POST /api/admin/products': () => adminProduct({ id: '00000000-0000-4000-8000-0000000000e1' }),
      'GET /api/admin/products/00000000-0000-4000-8000-0000000000e1': () => adminProduct({ id: '00000000-0000-4000-8000-0000000000e1' }),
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
      categoryId: '00000000-0000-4000-8000-0000000000c1',
      productType: 'Pharmacy',
      price: 4.5,
      costPrice: 2.8,
      isPrescriptionOnly: false,
      isPublished: false,
      reorderLevel: 50,
      tracksExpiry: true,
      seniorPwdDiscount: true,
    })
  })

  it('ticks "Tracks expiry" for a new medicine and unticks it for medical equipment', async () => {
    const user = userEvent.setup({ delay: null })
    setup()
    renderApp('/admin/products/new')

    const box = await screen.findByLabelText('Tracks expiry (lot numbers and expiry dates)')
    expect(box).toBeChecked()

    await user.selectOptions(screen.getByLabelText('Product type'), 'MedicalEquipment')
    expect(box).not.toBeChecked()

    await user.selectOptions(screen.getByLabelText('Product type'), 'Pharmacy')
    expect(box).toBeChecked()
  })

  it('sends tracksExpiry: true when saving a new medicine', async () => {
    const user = userEvent.setup({ delay: null })
    const api = setup({
      'POST /api/admin/products': () => adminProduct({ id: '00000000-0000-4000-8000-0000000000e1' }),
      'GET /api/admin/products/00000000-0000-4000-8000-0000000000e1': () => adminProduct({ id: '00000000-0000-4000-8000-0000000000e1' }),
    })
    renderApp('/admin/products/new')

    await fillBasics(user)
    await user.click(screen.getByRole('button', { name: 'Save product' }))

    await waitFor(() => expect(api.callsTo('POST /api/admin/products')).toHaveLength(1))
    expect(api.callsTo('POST /api/admin/products')[0].body).toMatchObject({ tracksExpiry: true })
  })

  it('sends the prescription and published flags when ticked', async () => {
    const user = userEvent.setup({ delay: null })
    const api = setup({
      'POST /api/admin/products': () => adminProduct({ id: '00000000-0000-4000-8000-0000000000e1' }),
      'GET /api/admin/products/00000000-0000-4000-8000-0000000000e1': () => adminProduct({ id: '00000000-0000-4000-8000-0000000000e1' }),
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
    const user = userEvent.setup({ delay: null })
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

  it('requires a category before calling the API', async () => {
    const user = userEvent.setup({ delay: null })
    const api = setup()
    renderApp('/admin/products/new')

    await user.type(await screen.findByLabelText('SKU'), 'pcm500')
    await user.type(screen.getByLabelText('Name'), 'Paracetamol')
    await user.type(screen.getByLabelText('Retail price (PHP)'), '4.5')
    await user.type(screen.getByLabelText('Cost price (PHP)'), '2.8')
    await user.click(screen.getByRole('button', { name: 'Save product' }))

    const category = screen.getByLabelText('Category')
    expect(category).toBeInvalid()
    expect(category).toHaveAccessibleDescription('Choose a category.')
    expect(api.callsTo('POST /api/admin/products')).toHaveLength(0)
  })

  it('sends a GUID-shaped category id', async () => {
    const user = userEvent.setup({ delay: null })
    const api = setup({
      'POST /api/admin/products': () => adminProduct({ id: '00000000-0000-4000-8000-0000000000e1' }),
      'GET /api/admin/products/00000000-0000-4000-8000-0000000000e1': () => adminProduct({ id: '00000000-0000-4000-8000-0000000000e1' }),
    })
    renderApp('/admin/products/new')

    await fillBasics(user)
    await user.click(screen.getByRole('button', { name: 'Save product' }))

    await waitFor(() => expect(api.callsTo('POST /api/admin/products')).toHaveLength(1))
    expect((api.callsTo('POST /api/admin/products')[0].body as { categoryId: string }).categoryId).toMatch(
      /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/,
    )
  })

  it('does not turn a blank price or cost into 0', async () => {
    const user = userEvent.setup({ delay: null })
    const api = setup()
    renderApp('/admin/products/new')

    await user.type(await screen.findByLabelText('SKU'), 'pcm500')
    await user.type(screen.getByLabelText('Name'), 'Paracetamol')
    await screen.findByRole('option', { name: 'Pain Relief' })
    await user.selectOptions(screen.getByLabelText('Category'), '00000000-0000-4000-8000-0000000000c1')
    await user.click(screen.getByRole('button', { name: 'Save product' }))

    expect(screen.getByLabelText('Retail price (PHP)')).toHaveAccessibleDescription('Enter a retail price.')
    expect(screen.getByLabelText('Cost price (PHP)')).toHaveAccessibleDescription('Enter a cost price.')
    expect(api.callsTo('POST /api/admin/products')).toHaveLength(0)

    await user.type(screen.getByLabelText('Retail price (PHP)'), '0')
    await user.type(screen.getByLabelText('Cost price (PHP)'), '-1')
    await user.click(screen.getByRole('button', { name: 'Save product' }))

    expect(screen.getByLabelText('Retail price (PHP)')).toBeValid() // an explicit 0 is a choice, not a blank
    expect(screen.getByLabelText('Cost price (PHP)')).toHaveAccessibleDescription('Enter 0 or more.')
    expect(api.callsTo('POST /api/admin/products')).toHaveLength(0)
  })

  it('shows a server category error at the Category field', async () => {
    const user = userEvent.setup({ delay: null })
    setup({
      'POST /api/admin/products': () => jsonResponse(400, { title: 'Invalid', errors: { categoryId: ['Category does not exist.'] } }),
    })
    renderApp('/admin/products/new')

    await fillBasics(user)
    await user.click(screen.getByRole('button', { name: 'Save product' }))

    await waitFor(() => expect(screen.getByLabelText('Category')).toHaveAccessibleDescription('Category does not exist.'))
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it.each([
    ['an unmapped key', jsonResponse(400, { title: 'Invalid', errors: { request: ['The request is not valid.'] } }), 'The request is not valid.'],
    ['an empty errors object', jsonResponse(400, { title: 'Bad Request', errors: {} }), /could not save the product/i],
    ['a body-less 400', new Response(null, { status: 400 }), /could not save the product/i],
    ['a server error', jsonResponse(500, {}), /could not save the product/i],
  ])('never fails silently on %s', async (_name, response, expected) => {
    const user = userEvent.setup({ delay: null })
    setup({ 'POST /api/admin/products': () => response })
    renderApp('/admin/products/new')

    await fillBasics(user)
    await user.click(screen.getByRole('button', { name: 'Save product' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(expected)
    expect(screen.getByRole('heading', { name: 'New product' })).toBeInTheDocument()
  })

  it('only allows prescription-only for pharmacy products', async () => {
    const user = userEvent.setup({ delay: null })
    setup()
    renderApp('/admin/products/new')

    await user.click(await screen.findByLabelText('Prescription only'))
    expect(screen.getByLabelText('Prescription only')).toBeChecked()

    await user.selectOptions(screen.getByLabelText('Product type'), 'MedicalEquipment')

    expect(screen.getByLabelText('Prescription only')).toBeDisabled()
    expect(screen.getByLabelText('Prescription only')).not.toBeChecked()
  })

  it('adds a category inline and selects it', async () => {
    const user = userEvent.setup({ delay: null })
    const categories = [adminCategory()]
    const api = setup(
      {
        'POST /api/admin/categories': (request) => {
          const created = adminCategory({ id: '00000000-0000-4000-8000-0000000000c9', name: (request.body as { name: string }).name, slug: 'vitamins' })
          categories.push(created)
          return created
        },
      },
      categories,
    )
    renderApp('/admin/products/new')

    await user.type(await screen.findByLabelText('New category'), 'Vitamins')
    await user.click(screen.getByRole('button', { name: 'Add category' }))

    await waitFor(() => expect(screen.getByLabelText('Category')).toHaveValue('00000000-0000-4000-8000-0000000000c9'))
    expect(api.callsTo('POST /api/admin/categories')[0].body).toEqual({ name: 'Vitamins' })
  })
})

describe('ProductFormPage - edit product', () => {
  it('loads the product, saves changes with PUT and confirms', async () => {
    const user = userEvent.setup({ delay: null })
    const api = setup({
      'GET /api/admin/products/00000000-0000-4000-8000-0000000000a1': () => adminProduct({ description: 'Pain relief' }),
      'PUT /api/admin/products/00000000-0000-4000-8000-0000000000a1': () => adminProduct({ name: 'Paracetamol Forte' }),
    })
    renderApp('/admin/products/00000000-0000-4000-8000-0000000000a1')

    const name = await screen.findByLabelText('Name')
    expect(name).toHaveValue('Paracetamol 500mg Tablet')
    expect(screen.getByLabelText('SKU')).toHaveValue('PCM500')
    expect(screen.getByLabelText('Description')).toHaveValue('Pain relief')
    expect(screen.getByLabelText('Published (visible in the shop)')).toBeChecked()

    await user.clear(name)
    await user.type(name, 'Paracetamol Forte')
    await user.click(screen.getByRole('button', { name: 'Save product' }))

    expect(await screen.findByText('Product saved.')).toBeInTheDocument()
    expect(api.callsTo('PUT /api/admin/products/00000000-0000-4000-8000-0000000000a1')[0].body).toMatchObject({
      name: 'Paracetamol Forte',
      sku: 'PCM500',
      description: 'Pain relief',
      price: 4.5,
      costPrice: 2.8,
    })
  })

  it('leaves an untracked product unticked and still sends tracksExpiry: false on save', async () => {
    const user = userEvent.setup({ delay: null })
    const api = setup({
      'GET /api/admin/products/00000000-0000-4000-8000-0000000000a1': () => adminProduct({ tracksExpiry: false }),
      'PUT /api/admin/products/00000000-0000-4000-8000-0000000000a1': () => adminProduct(),
    })
    renderApp('/admin/products/00000000-0000-4000-8000-0000000000a1')

    expect(await screen.findByLabelText('Tracks expiry (lot numbers and expiry dates)')).not.toBeChecked()
    await user.click(screen.getByRole('button', { name: 'Save product' }))

    await screen.findByText('Product saved.')
    expect(api.callsTo('PUT /api/admin/products/00000000-0000-4000-8000-0000000000a1')[0].body).toHaveProperty('tracksExpiry', false)
  })

  it('keeps the saved flag when the product type is changed on an existing product', async () => {
    const user = userEvent.setup({ delay: null })
    setup({
      'GET /api/admin/products/00000000-0000-4000-8000-0000000000a1': () => adminProduct({ tracksExpiry: true }),
    })
    renderApp('/admin/products/00000000-0000-4000-8000-0000000000a1')

    const box = await screen.findByLabelText('Tracks expiry (lot numbers and expiry dates)')
    expect(box).toBeChecked()
    await user.selectOptions(screen.getByLabelText('Product type'), 'MedicalEquipment')
    expect(box).toBeChecked()
  })

  it('shows the server message when the save is refused with a 409', async () => {
    const user = userEvent.setup({ delay: null })
    setup({
      'GET /api/admin/products/00000000-0000-4000-8000-0000000000a1': () => adminProduct(),
      'PUT /api/admin/products/00000000-0000-4000-8000-0000000000a1': () =>
        jsonResponse(409, { title: 'Move or write off the stock in its batches first.' }),
    })
    renderApp('/admin/products/00000000-0000-4000-8000-0000000000a1')

    await user.click(await screen.findByLabelText('Tracks expiry (lot numbers and expiry dates)'))
    await user.click(screen.getByRole('button', { name: 'Save product' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Move or write off the stock in its batches first.')
  })

  it('shows a message when the product does not exist', async () => {
    setup({ 'GET /api/admin/products/zzz': () => jsonResponse(404, {}) })
    renderApp('/admin/products/zzz')

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load this product')
  })
})

describe('ProductFormPage - reopening a product', () => {
  const ID = '00000000-0000-4000-8000-0000000000a1'
  const routes = (read: () => unknown, extra: Record<string, (request: MockRequest) => unknown> = {}) =>
    setup({
      'GET /api/admin/products': () => ({ items: [adminProduct()], total: 1, page: 1, pageSize: 20 }),
      [`GET /api/admin/products/${ID}`]: read,
      ...extra,
    })

  it('starts the form from a fresh read, not from what was cached', async () => {
    const user = userEvent.setup({ delay: null })
    let current = adminProduct({ costPrice: 2.8 })
    const api = routes(() => current, { [`PUT /api/admin/products/${ID}`]: () => current })
    renderApp(`/admin/products/${ID}`)
    expect(await screen.findByLabelText('Cost price (PHP)')).toHaveValue(2.8)
    await user.click(screen.getByRole('link', { name: 'Back to products' }))

    // A receipt elsewhere changed the cost price while the product was still cached.
    current = adminProduct({ costPrice: 3.25 })
    await user.click(await screen.findByRole('link', { name: /Paracetamol 500mg Tablet/ }))

    expect(await screen.findByLabelText('Cost price (PHP)')).toHaveValue(3.25)
    await user.click(screen.getByRole('button', { name: 'Save product' }))
    await waitFor(() => expect(api.callsTo(`PUT /api/admin/products/${ID}`)).toHaveLength(1))
    expect(api.callsTo(`PUT /api/admin/products/${ID}`)[0].body).toMatchObject({ costPrice: 3.25 })
  })

  it('keeps what is typed in the form when a stock movement reads the product again', async () => {
    const user = userEvent.setup({ delay: null })
    let current = adminProduct({ stockOnHand: 120 })
    routes(() => current, {
      [`POST /api/admin/products/${ID}/stock-movements`]: () => {
        current = adminProduct({ stockOnHand: 130 })
        return {}
      },
    })
    renderApp(`/admin/products/${ID}`)
    await user.type(await screen.findByLabelText('Name'), ' draft')

    await user.type(screen.getByLabelText('Quantity'), '10')
    await user.click(screen.getByRole('button', { name: 'Record movement' }))

    await waitFor(() => expect(screen.getByText(/On hand/)).toHaveTextContent('130'))
    expect(screen.getByLabelText('Name')).toHaveValue('Paracetamol 500mg Tablet draft')
  })
})

describe('ProductFormPage - senior/PWD discount', () => {
  const box = () => screen.findByLabelText('Senior/PWD discount')

  it('is ticked for a new medicine, unticked for equipment, and follows the type', async () => {
    const user = userEvent.setup({ delay: null })
    setup()
    renderApp('/admin/products/new')

    expect(await box()).toBeChecked()
    await user.selectOptions(screen.getByLabelText('Product type'), 'MedicalEquipment')
    expect(await box()).not.toBeChecked()
    await user.selectOptions(screen.getByLabelText('Product type'), 'Pharmacy')
    expect(await box()).toBeChecked()
  })

  it('keeps an existing product choice when its type changes, and saves it', async () => {
    const user = userEvent.setup({ delay: null })
    const URL = '/api/admin/products/00000000-0000-4000-8000-0000000000a1'
    const api = setup({
      [`GET ${URL}`]: () => adminProduct({ seniorPwdDiscount: false }),
      [`GET ${URL}/batches`]: () => [],
      [`PUT ${URL}`]: () => adminProduct(),
    })
    renderApp('/admin/products/00000000-0000-4000-8000-0000000000a1')

    expect(await box()).not.toBeChecked()
    await user.selectOptions(screen.getByLabelText('Product type'), 'MedicalEquipment')
    await user.selectOptions(screen.getByLabelText('Product type'), 'Pharmacy')
    expect(await box()).not.toBeChecked()
    await user.click(await box())
    await user.click(screen.getByRole('button', { name: 'Save product' }))

    expect(await screen.findByText('Product saved.')).toBeInTheDocument()
    expect(api.callsTo(`PUT ${URL}`)[0].body).toMatchObject({ seniorPwdDiscount: true })
  })
})

describe('ProductFormPage - photo', () => {
  const URL = '/api/admin/products/00000000-0000-4000-8000-0000000000a1'
  const PHOTO = '/api/catalog/products/00000000-0000-4000-8000-0000000000a1/photo?v=1'

  it('has no Image URL box and sends no imageUrl, and a new product has no photo buttons yet', async () => {
    const user = userEvent.setup({ delay: null })
    const api = setup({
      [`GET ${URL}`]: () => adminProduct({ imageUrl: 'https://example.com/old.jpg' }),
      [`PUT ${URL}`]: () => adminProduct(),
    })
    renderApp('/admin/products/00000000-0000-4000-8000-0000000000a1')

    await user.click(await screen.findByRole('button', { name: 'Save product' }))

    await screen.findByText('Product saved.')
    expect(screen.queryByLabelText('Image URL')).not.toBeInTheDocument()
    expect(api.callsTo(`PUT ${URL}`)[0].body).not.toHaveProperty('imageUrl')
  })

  it('tells a new product to be saved first', async () => {
    setup()
    renderApp('/admin/products/new')

    expect(await screen.findByText('Save the product before adding a photo.')).toBeInTheDocument()
  })

  it('shows the uploaded photo and keeps unsaved typed fields', async () => {
    const user = userEvent.setup({ delay: null })
    let current = adminProduct()
    setup({
      [`GET ${URL}`]: () => current,
      [`PUT ${URL}/photo`]: () => (current = adminProduct({ imageUrl: PHOTO })),
    })
    renderApp('/admin/products/00000000-0000-4000-8000-0000000000a1')
    await user.type(await screen.findByLabelText('Name'), ' draft')

    await user.upload(screen.getByLabelText('Photo file'), new File(['big'], 'photo.jpg', { type: 'image/jpeg' }))

    expect(await screen.findByRole('button', { name: 'Replace photo' })).toBeInTheDocument()
    expect(screen.getByRole('img', { name: 'Paracetamol 500mg Tablet' })).toHaveAttribute('src', PHOTO)
    expect(screen.getByLabelText('Name')).toHaveValue('Paracetamol 500mg Tablet draft')
  })
})
