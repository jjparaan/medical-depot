import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { productsApi } from './api'
import { ApiError } from '@/shared/api/client'
import type { AdminProduct, ProductInput } from './types'
import type { ProductType } from '@/shared/api/types'
import { ToggleField, Field, firstError } from '@/shared/components/Field'
import { splitErrors } from '@/shared/lib/formErrors'
import { PhotoSection } from './PhotoSection'
import { StockPanel } from './StockPanel'
import { notify } from '@/shared/lib/notify'
import { Loading } from '@/shared/components/Loading'
import { useReveal } from '@/shared/lib/useSlow'

interface FormValues {
  sku: string
  name: string
  genericName: string
  manufacturer: string
  description: string
  categoryId: string
  productType: ProductType
  price: string
  costPrice: string
  reorderLevel: string
  isPrescriptionOnly: boolean
  isPublished: boolean
  tracksExpiry: boolean
  seniorPwdDiscount: boolean
}

const emptyValues: FormValues = {
  sku: '',
  name: '',
  genericName: '',
  manufacturer: '',
  description: '',
  categoryId: '',
  productType: 'Pharmacy',
  price: '',
  costPrice: '',
  reorderLevel: '0',
  isPrescriptionOnly: false,
  isPublished: false,
  tracksExpiry: true,
  seniorPwdDiscount: true,
}

const fromProduct = (p: AdminProduct): FormValues => ({
  sku: p.sku,
  name: p.name,
  genericName: p.genericName ?? '',
  manufacturer: p.manufacturer ?? '',
  description: p.description ?? '',
  categoryId: p.categoryId,
  productType: p.productType,
  price: String(p.price),
  costPrice: String(p.costPrice),
  reorderLevel: String(p.reorderLevel),
  isPrescriptionOnly: p.isPrescriptionOnly,
  isPublished: p.isPublished,
  tracksExpiry: p.tracksExpiry,
  seniorPwdDiscount: p.seniorPwdDiscount,
})

const blankToNull = (text: string) => text.trim() || null

/** Keys the form renders next to a field; any other server error becomes a form-level alert. */
const fieldKeys = [
  'sku', 'name', 'genericName', 'manufacturer', 'description', 'categoryId', 'productType',
  'price', 'costPrice', 'reorderLevel', 'isPrescriptionOnly',
]

/** Client-side checks that mirror the server's, so common mistakes get a message at the field without a round trip. */
function validate(v: FormValues): Record<string, string[]> {
  const errors: Record<string, string[]> = {}
  if (v.categoryId === '') errors.categoryId = ['Choose a category.']

  for (const [key, label] of [['price', 'a retail price'], ['costPrice', 'a cost price']] as const) {
    const text = v[key].trim()
    if (text === '') errors[key] = [`Enter ${label}.`]
    else if (!Number.isFinite(Number(text))) errors[key] = ['Enter a valid number.']
    else if (Number(text) < 0) errors[key] = ['Enter 0 or more.']
  }

  const reorder = v.reorderLevel.trim()
  if (reorder === '' || !Number.isInteger(Number(reorder)) || Number(reorder) < 0) {
    errors.reorderLevel = ['Enter a whole number, 0 or more.']
  }
  return errors
}

const toInput = (v: FormValues): ProductInput => ({
  sku: v.sku.trim(),
  name: v.name.trim(),
  genericName: blankToNull(v.genericName),
  manufacturer: blankToNull(v.manufacturer),
  description: blankToNull(v.description),
  categoryId: v.categoryId,
  productType: v.productType,
  price: Number(v.price),
  costPrice: Number(v.costPrice),
  isPrescriptionOnly: v.productType === 'Pharmacy' && v.isPrescriptionOnly,
  isPublished: v.isPublished,
  reorderLevel: Number(v.reorderLevel),
  tracksExpiry: v.tracksExpiry,
  seniorPwdDiscount: v.seniorPwdDiscount,
})

export function ProductFormPage() {
  const { id } = useParams()
  return id ? (
    <EditProduct key={id} id={id} />
  ) : (
    <div className="stack">
      <h1>New product</h1>
      <PhotoSection />
      <ProductForm />
    </div>
  )
}

function EditProduct({ id }: { id: string }) {
  // Read afresh on arrival: a cached copy can be out of date (receiving stock changes the cost price).
  const product = useQuery({
    queryKey: ['admin', 'product', id],
    queryFn: () => productsApi.product(id),
    refetchOnMount: 'always',
  })
  // The form keeps the product it started from, so a later read never discards what has been typed.
  const [initial, setInitial] = useState<AdminProduct | null>(null)
  if (!initial && product.isFetchedAfterMount && product.isSuccess) setInitial(product.data)

  const reveal = useReveal(!initial && !(product.isError && !product.isFetching))
  if (!initial) {
    if (product.isError && !product.isFetching) {
      return (
        <div role="alert" className="alert alert--error">
          Could not load this product. <Link to="/admin/products" className="tap-link">
            Back to products
          </Link>
        </div>
      )
    }
    return <Loading label="Loading product…" shape="form" />
  }

  return (
    <div className={reveal ? 'stack reveal' : 'stack'}>
      <h1>Edit product</h1>
      {/* The latest read, so a new photo shows while the form below keeps what has been typed. */}
      <PhotoSection product={product.data ?? initial} />
      <ProductForm product={initial} />
      <StockPanel product={product.data ?? initial} />
    </div>
  )
}

function ProductForm({ product }: { product?: AdminProduct }) {
  const navigate = useNavigate()
  const queryClient = useQueryClient()

  const [values, setValues] = useState<FormValues>(product ? fromProduct(product) : emptyValues)
  const [errors, setErrors] = useState<Record<string, string[]>>({})
  const [newCategory, setNewCategory] = useState('')
  const [categoryError, setCategoryError] = useState<string | null>(null)

  const categories = useQuery({ queryKey: ['admin', 'categories'], queryFn: productsApi.categories })

  const set = <K extends keyof FormValues>(key: K, value: FormValues[K]) =>
    setValues((current) => ({ ...current, [key]: value }))

  const save = useMutation({
    mutationFn: (input: ProductInput) =>
      product ? productsApi.updateProduct(product.id, input) : productsApi.createProduct(input),
    onSuccess: async (result) => {
      notify.success(product ? 'Product saved.' : 'Product created.')
      await queryClient.invalidateQueries({ queryKey: ['admin'] })
      await queryClient.invalidateQueries({ queryKey: ['catalog'] })
      if (!product) navigate(`/admin/products/${result.id}`, { replace: true })
    },
    onError: (error) => {
      // A conflict carries the server's own sentence (for example "Move or write off the stock in its batches first.").
      if (error instanceof ApiError && error.status === 409) {
        setErrors({ form: [error.message] })
        return
      }
      const { fieldErrors, formMessage } = splitErrors(error, fieldKeys, 'Could not save the product. Please try again.')
      setErrors(formMessage ? { ...fieldErrors, form: [formMessage] } : fieldErrors)
    },
  })

  const addCategory = useMutation({
    mutationFn: productsApi.createCategory,
    onSuccess: async (category) => {
      await queryClient.invalidateQueries({ queryKey: ['admin', 'categories'] })
      set('categoryId', category.id)
      setNewCategory('')
      setCategoryError(null)
    },
    onError: (error) =>
      setCategoryError(
        error instanceof ApiError ? (firstError(error.errors, 'name') ?? error.message) : 'Could not add the category.',
      ),
  })

  function onSubmit(event: FormEvent) {
    event.preventDefault()
    const local = validate(values)
    setErrors(local)
    if (Object.keys(local).length === 0) save.mutate(toInput(values))
  }

  const error = (key: string) => firstError(errors, key)

  return (
    <form className="stack" onSubmit={onSubmit} noValidate>
      {error('form') && <div role="alert" className="alert alert--error">{error('form')}</div>}

      <div className="form-grid form-grid--2">
        <Field id="sku" label="SKU" error={error('sku')}>
          <input id="sku" value={values.sku} onChange={(e) => set('sku', e.target.value)} />
        </Field>
        <Field id="name" label="Name" error={error('name')}>
          <input id="name" value={values.name} onChange={(e) => set('name', e.target.value)} />
        </Field>
        <Field id="genericName" label="Generic name" error={error('genericName')}>
          <input id="genericName" value={values.genericName} onChange={(e) => set('genericName', e.target.value)} />
        </Field>
        <Field id="manufacturer" label="Manufacturer" error={error('manufacturer')}>
          <input id="manufacturer" value={values.manufacturer} onChange={(e) => set('manufacturer', e.target.value)} />
        </Field>
      </div>

      <div className="form-grid form-grid--2">
        <Field id="categoryId" label="Category" error={error('categoryId')}>
          <select id="categoryId" value={values.categoryId} onChange={(e) => set('categoryId', e.target.value)}>
            <option value="">Select a category</option>
            {categories.data?.map((category) => (
              <option key={category.id} value={category.id}>
                {category.name}
              </option>
            ))}
          </select>
        </Field>
        <Field id="productType" label="Product type" error={error('productType')}>
          <select
            id="productType"
            value={values.productType}
            onChange={(e) => {
              const productType = e.target.value as ProductType
              setValues((current) => ({
                ...current,
                productType,
                isPrescriptionOnly: productType === 'Pharmacy' ? current.isPrescriptionOnly : false,
                // A new medicine tracks expiry by default and new equipment does not; an existing product keeps its choice.
                tracksExpiry: product ? current.tracksExpiry : productType === 'Pharmacy',
                // The same for the discount: medicines get it, equipment does not.
                seniorPwdDiscount: product ? current.seniorPwdDiscount : productType === 'Pharmacy',
              }))
            }}
          >
            <option value="Pharmacy">Medicine (pharmacy)</option>
            <option value="MedicalEquipment">Medical equipment</option>
          </select>
        </Field>
      </div>

      <div className="row row--end">
        <Field id="newCategory" label="New category" error={categoryError ?? undefined}>
          <input
            id="newCategory"
            value={newCategory}
            onChange={(e) => setNewCategory(e.target.value)}
            onKeyDown={(e) => {
              // Enter here must add the category, not submit the whole product form.
              if (e.key === 'Enter') {
                e.preventDefault()
                if (newCategory.trim()) addCategory.mutate(newCategory.trim())
              }
            }}
          />
        </Field>
        <button
          type="button"
          className="btn"
          disabled={addCategory.isPending || newCategory.trim() === ''}
          onClick={() => addCategory.mutate(newCategory.trim())}
        >
          Add category
        </button>
      </div>

      <div className="form-grid form-grid--2">
        <Field id="price" label="Retail price (PHP)" error={error('price')}>
          <input id="price" type="number" step="0.01" min="0" inputMode="decimal" value={values.price} onChange={(e) => set('price', e.target.value)} />
        </Field>
        <Field id="costPrice" label="Cost price (PHP)" error={error('costPrice')}>
          <input id="costPrice" type="number" step="0.01" min="0" inputMode="decimal" value={values.costPrice} onChange={(e) => set('costPrice', e.target.value)} />
        </Field>
        <Field id="reorderLevel" label="Reorder level" error={error('reorderLevel')}>
          <input id="reorderLevel" type="number" step="1" min="0" inputMode="numeric" value={values.reorderLevel} onChange={(e) => set('reorderLevel', e.target.value)} />
        </Field>
      </div>

      <Field id="description" label="Description" error={error('description')}>
        <textarea id="description" value={values.description} onChange={(e) => set('description', e.target.value)} />
      </Field>

      <ToggleField
        id="isPrescriptionOnly"
        label="Prescription only"
        checked={values.isPrescriptionOnly}
        disabled={values.productType !== 'Pharmacy'}
        onChange={(checked) => set('isPrescriptionOnly', checked)}
        error={error('isPrescriptionOnly')}
      />
      <ToggleField
        id="tracksExpiry"
        label="Tracks expiry (lot numbers and expiry dates)"
        checked={values.tracksExpiry}
        onChange={(checked) => set('tracksExpiry', checked)}
      />
      <ToggleField
        id="seniorPwdDiscount"
        label="Senior/PWD discount"
        checked={values.seniorPwdDiscount}
        onChange={(checked) => set('seniorPwdDiscount', checked)}
      />
      <ToggleField
        id="isPublished"
        label="Published (visible in the shop)"
        checked={values.isPublished}
        onChange={(checked) => set('isPublished', checked)}
      />

      <div className="row">
        <button type="submit" className="btn btn-primary" disabled={save.isPending}>
          Save product
        </button>
        <Link to="/admin/products" className="btn">
          Back to products
        </Link>
      </div>
    </form>
  )
}
