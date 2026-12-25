import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Toaster } from 'sonner'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { PhotoSection } from './PhotoSection'
import { shrinkPhoto, UnreadablePhoto } from './shrinkPhoto'
import { adminProduct } from '@/shared/test/fixtures'
import { jsonResponse, mockApi } from '@/shared/test/mockApi'
import type { AdminProduct } from './types'

vi.mock('./shrinkPhoto', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./shrinkPhoto')>()),
  shrinkPhoto: vi.fn(),
}))

const URL = '/api/admin/products/00000000-0000-4000-8000-0000000000a1/photo'
const PHOTO = '/api/catalog/products/00000000-0000-4000-8000-0000000000a1/photo?v=1'
const shrunk = new Blob(['small'], { type: 'image/jpeg' })
const picked = () => new File(['big'], 'photo.jpg', { type: 'image/jpeg' })

beforeEach(() => {
  vi.mocked(shrinkPhoto).mockReset().mockResolvedValue(shrunk)
})

function show(product?: AdminProduct) {
  const queryClient = new QueryClient()
  const invalidate = vi.spyOn(queryClient, 'invalidateQueries')
  render(
    <QueryClientProvider client={queryClient}>
      <PhotoSection product={product} />
      <Toaster />
    </QueryClientProvider>,
  )
  return { invalidate }
}

describe('PhotoSection', () => {
  it('asks for a new product to be saved first', () => {
    show()

    expect(screen.getByRole('heading', { name: 'Photo' })).toBeInTheDocument()
    expect(screen.getByText('Save the product before adding a photo.')).toBeInTheDocument()
    expect(screen.queryByRole('button')).not.toBeInTheDocument()
  })

  it('without a photo shows the drawing and Choose photo, but no Remove', () => {
    show(adminProduct())

    expect(screen.getByRole('img', { name: 'Paracetamol 500mg Tablet (illustration)' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Choose photo' })).toBeEnabled()
    expect(screen.queryByRole('button', { name: 'Remove' })).not.toBeInTheDocument()
    expect(screen.getByLabelText('Photo file')).toHaveAttribute('accept', 'image/*')
  })

  it('with a photo shows it, Replace photo and Remove', () => {
    show(adminProduct({ imageUrl: PHOTO }))

    expect(screen.getByRole('img', { name: 'Paracetamol 500mg Tablet' })).toHaveAttribute('src', PHOTO)
    expect(screen.getByRole('button', { name: 'Replace photo' })).toBeEnabled()
    expect(screen.getByRole('button', { name: 'Remove' })).toBeEnabled()
  })

  it('opens the file picker from the button', async () => {
    const user = userEvent.setup({ delay: null })
    show(adminProduct())
    const open = vi.spyOn(screen.getByLabelText<HTMLInputElement>('Photo file'), 'click')

    await user.click(screen.getByRole('button', { name: 'Choose photo' }))

    expect(open).toHaveBeenCalled()
  })

  it('shrinks the picked file, PUTs the result and confirms', async () => {
    const user = userEvent.setup({ delay: null })
    const api = mockApi({ [`PUT ${URL}`]: () => adminProduct({ imageUrl: PHOTO }) })
    const { invalidate } = show(adminProduct())
    const file = picked()

    await user.upload(screen.getByLabelText('Photo file'), file)

    expect(await screen.findByText('Photo saved.')).toBeInTheDocument()
    expect(shrinkPhoto).toHaveBeenCalledWith(file)
    const [call] = api.callsTo(`PUT ${URL}`)
    expect(call.body).toBe(shrunk)
    expect(call.headers.get('Content-Type')).toBe('image/jpeg')
    expect(invalidate).toHaveBeenCalledWith({ queryKey: ['admin'] })
    expect(invalidate).toHaveBeenCalledWith({ queryKey: ['catalog'] })
  })

  it('disables the buttons, which read "Uploading…", while the photo is sent', async () => {
    const user = userEvent.setup({ delay: null })
    let answer: (value: unknown) => void = () => {}
    mockApi({ [`PUT ${URL}`]: () => new Promise((resolve) => (answer = resolve)) })
    show(adminProduct({ imageUrl: PHOTO }))

    await user.upload(screen.getByLabelText('Photo file'), picked())

    const busy = await screen.findAllByRole('button', { name: 'Uploading…' })
    expect(busy).toHaveLength(2)
    busy.forEach((button) => expect(button).toBeDisabled())

    answer(adminProduct({ imageUrl: PHOTO }))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Replace photo' })).toBeEnabled())
  })

  it('says so when the picture cannot be opened, and sends nothing', async () => {
    const user = userEvent.setup({ delay: null })
    const api = mockApi({})
    vi.mocked(shrinkPhoto).mockRejectedValue(new UnreadablePhoto())
    show(adminProduct())

    await user.upload(screen.getByLabelText('Photo file'), new File(['x'], 'photo.heic', { type: 'image/heic' }))

    expect(await screen.findByText('This picture cannot be opened here. Use a JPEG or PNG.')).toBeInTheDocument()
    expect(api.calls).toHaveLength(0)
  })

  it.each([
    ['the server’s message', jsonResponse(400, { errors: { photo: ['The photo is too large.'] } }), 'The photo is too large.'],
    ['a plain message', jsonResponse(500, {}), 'Could not upload the photo. Please try again.'],
  ])('shows %s when the upload fails', async (_name, response, message) => {
    const user = userEvent.setup({ delay: null })
    mockApi({ [`PUT ${URL}`]: () => response })
    show(adminProduct())

    await user.upload(screen.getByLabelText('Photo file'), picked())

    expect(await screen.findByText(message)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Choose photo' })).toBeEnabled()
  })

  it('uploads again when the same file is picked twice', async () => {
    const user = userEvent.setup({ delay: null })
    const api = mockApi({ [`PUT ${URL}`]: () => adminProduct() })
    show(adminProduct())
    const file = picked()

    await user.upload(screen.getByLabelText('Photo file'), file)
    await waitFor(() => expect(api.callsTo(`PUT ${URL}`)).toHaveLength(1))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Choose photo' })).toBeEnabled())
    await user.upload(screen.getByLabelText('Photo file'), file)

    await waitFor(() => expect(api.callsTo(`PUT ${URL}`)).toHaveLength(2))
  })

  it('asks before removing, then DELETEs and confirms', async () => {
    const user = userEvent.setup({ delay: null })
    const api = mockApi({ [`DELETE ${URL}`]: () => adminProduct() })
    show(adminProduct({ imageUrl: PHOTO }))

    await user.click(screen.getByRole('button', { name: 'Remove' }))
    const dialog = screen.getByRole('dialog', { name: 'Remove photo' })
    expect(api.calls).toHaveLength(0)

    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(api.calls).toHaveLength(0)

    await user.click(screen.getByRole('button', { name: 'Remove' }))
    await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Remove photo' }))

    expect(await screen.findByText('Photo removed.')).toBeInTheDocument()
    expect(api.callsTo(`DELETE ${URL}`)).toHaveLength(1)
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
  })

  it('shows a message when the removal fails', async () => {
    const user = userEvent.setup({ delay: null })
    mockApi({ [`DELETE ${URL}`]: () => jsonResponse(500, {}) })
    show(adminProduct({ imageUrl: PHOTO }))

    await user.click(screen.getByRole('button', { name: 'Remove' }))
    await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Remove photo' }))

    expect(await screen.findByText('Could not remove the photo. Please try again.')).toBeInTheDocument()
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
  })
})
