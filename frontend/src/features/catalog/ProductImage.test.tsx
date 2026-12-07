import { fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { pickIllustration } from './illustrations'
import { ProductImage } from './ProductImage'

describe('pickIllustration', () => {
  it.each([
    ['Pain Relief', 'pill'],
    ['First Aid', 'first-aid'],
    ['Diagnostic Devices', 'diagnostic'],
    ['Mobility Aids', 'mobility'],
    ['Vitamins & Supplements', 'vitamin'],
    ['PAIN RELIEF', 'pill'],
    ['first aid', 'first-aid'],
  ])('maps the category "%s" to %s', (category, kind) => {
    expect(pickIllustration(category, 'Pharmacy')).toBe(kind)
  })

  it('falls back to the product type, then to a neutral box', () => {
    expect(pickIllustration('Something else', 'Pharmacy')).toBe('medicine')
    expect(pickIllustration(null, 'MedicalEquipment')).toBe('device')
    expect(pickIllustration('Something else')).toBe('generic')
  })
})

describe('ProductImage', () => {
  it('draws the illustration of the category and labels it with the product name', () => {
    render(<ProductImage name="Crutch" categoryName="Mobility Aids" productType="MedicalEquipment" />)

    const image = screen.getByRole('img', { name: 'Crutch (illustration)' })
    expect(image).toHaveAttribute('data-illustration', 'mobility')
    expect(image.querySelector('svg')).not.toBeNull()
  })

  it('uses the type fallback when the category is unknown', () => {
    render(<ProductImage name="Syrup" categoryName="Unlisted" productType="Pharmacy" />)

    expect(screen.getByRole('img', { name: 'Syrup (illustration)' })).toHaveAttribute('data-illustration', 'medicine')
  })

  it('can be decorative so the name is not announced twice', () => {
    const { container } = render(<ProductImage name="Plaster" categoryName="First Aid" decorative />)

    expect(screen.queryByRole('img')).not.toBeInTheDocument()
    expect(container.firstElementChild).toHaveAttribute('aria-hidden', 'true')
    expect(container.firstElementChild).toHaveAttribute('data-illustration', 'first-aid')
  })

  it('renders a lazy photo when imageUrl is given', () => {
    render(<ProductImage name="Thermometer" categoryName="Diagnostic Devices" imageUrl="https://example.test/t.jpg" />)

    const photo = screen.getByRole('img', { name: 'Thermometer' })
    expect(photo).toHaveAttribute('src', 'https://example.test/t.jpg')
    expect(photo).toHaveAttribute('loading', 'lazy')
  })

  it('falls back to the illustration when the photo fails to load', () => {
    render(<ProductImage name="Thermometer" categoryName="Diagnostic Devices" imageUrl="https://example.test/broken.jpg" />)

    fireEvent.error(screen.getByRole('img', { name: 'Thermometer' }))

    expect(screen.getByRole('img', { name: 'Thermometer (illustration)' })).toHaveAttribute('data-illustration', 'diagnostic')
  })

  it.each([null, undefined, '', '   '])('shows the illustration for imageUrl %j', (imageUrl) => {
    render(<ProductImage name="Box" imageUrl={imageUrl} />)

    expect(screen.getByRole('img', { name: 'Box (illustration)' })).toHaveAttribute('data-illustration', 'generic')
  })
})
