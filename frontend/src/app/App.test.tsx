import { screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { renderApp } from '@/shared/test/render'

describe('App shell', () => {
  it('wraps pages in the public layout with navigation', () => {
    renderApp('/nowhere')

    expect(screen.getByRole('link', { name: 'Medical Depot' })).toHaveAttribute('href', '/')
    const nav = screen.getByRole('navigation', { name: 'Main' })
    expect(within(nav).getByRole('link', { name: 'Products' })).toHaveAttribute('href', '/')
    expect(within(nav).getByRole('link', { name: /^Inquiry list/ })).toHaveAttribute('href', '/inquiry')
    expect(screen.getByRole('heading', { name: 'Page not found' })).toBeInTheDocument()
  })
})
