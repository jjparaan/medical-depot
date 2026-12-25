import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { productsApi } from './api'
import { shrinkPhoto, UnreadablePhoto } from './shrinkPhoto'
import type { AdminProduct } from './types'
import { ProductImage } from '@/features/catalog'
import { ApiError } from '@/shared/api/client'
import { firstError } from '@/shared/components/Field'
import { Modal } from '@/shared/components/Modal'
import { notify } from '@/shared/lib/notify'

const REMOVE_TITLE_ID = 'remove-photo-title'

/** The product's photo. It saves as soon as it is picked, apart from the product form (and outside it). */
export function PhotoSection({ product }: { product?: AdminProduct }) {
  return (
    <section className="card stack" aria-labelledby="photo-heading">
      <h2 id="photo-heading">Photo</h2>
      {product ? <Photo product={product} /> : <p className="muted">Save the product before adding a photo.</p>}
    </section>
  )
}

function Photo({ product }: { product: AdminProduct }) {
  const queryClient = useQueryClient()
  const input = useRef<HTMLInputElement>(null)
  const choose = useRef<HTMLButtonElement>(null)
  const [confirming, setConfirming] = useState(false)
  // Where focus goes when the dialog closes: back to Remove, or to Choose photo once there is nothing left to remove.
  const afterDialog = useRef<HTMLButtonElement | null>(null)

  const refresh = () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: ['admin'] }),
      queryClient.invalidateQueries({ queryKey: ['catalog'] }),
    ])

  const upload = useMutation({
    mutationFn: async (file: File) => productsApi.uploadPhoto(product.id, await shrinkPhoto(file)),
    onSuccess: async () => {
      notify.success('Photo saved.')
      await refresh()
    },
    onError: (error) => {
      if (error instanceof UnreadablePhoto) {
        notify.error('This picture cannot be opened here. Use a JPEG or PNG.')
        return
      }
      const reason = error instanceof ApiError ? firstError(error.errors, 'photo') : undefined
      notify.error(reason ?? 'Could not upload the photo. Please try again.')
    },
  })

  const remove = useMutation({
    mutationFn: () => productsApi.removePhoto(product.id),
    onSuccess: async () => {
      notify.success('Photo removed.')
      await refresh()
    },
    onError: () => notify.error('Could not remove the photo. Please try again.'),
  })

  const busy = upload.isPending || remove.isPending
  const hasPhoto = product.imageUrl !== null

  return (
    <>
      <div className="photo-preview">
        <ProductImage
          name={product.name}
          categoryName={product.categoryName}
          productType={product.productType}
          imageUrl={product.imageUrl}
        />
      </div>
      <input
        ref={input}
        type="file"
        accept="image/*"
        className="sr-only"
        tabIndex={-1}
        aria-label="Photo file"
        onChange={(event) => {
          const file = event.target.files?.[0]
          // Emptied so that picking the same file again is a new change.
          event.target.value = ''
          if (file) upload.mutate(file)
        }}
      />
      <div className="row">
        <button ref={choose} type="button" className="btn" disabled={busy} onClick={() => input.current?.click()}>
          {upload.isPending ? 'Uploading…' : hasPhoto ? 'Replace photo' : 'Choose photo'}
        </button>
        {hasPhoto && (
          <button
            type="button"
            className="btn btn-danger"
            disabled={busy}
            onClick={(event) => {
              afterDialog.current = event.currentTarget
              setConfirming(true)
            }}
          >
            Remove
          </button>
        )}
      </div>

      {confirming && (
        <Modal
          labelledBy={REMOVE_TITLE_ID}
          // Not while removing: the buttons behind are disabled then and could not take the focus back.
          onClose={() => !remove.isPending && setConfirming(false)}
          returnFocusTo={afterDialog}
        >
          <div className="stack">
            <h2 id={REMOVE_TITLE_ID}>Remove the photo of {product.name}?</h2>
            <p>The shop will show the drawing instead. To bring the photo back, you would have to upload it again.</p>
            <div className="row row--actions">
              <button type="button" className="btn" disabled={remove.isPending} onClick={() => setConfirming(false)}>
                Cancel
              </button>
              <button
                type="button"
                className="btn btn-danger"
                disabled={remove.isPending}
                onClick={() =>
                  remove.mutate(undefined, {
                    onSuccess: () => {
                      afterDialog.current = choose.current
                    },
                    onSettled: () => setConfirming(false),
                  })
                }
              >
                Remove photo
              </button>
            </div>
          </div>
        </Modal>
      )}
    </>
  )
}
