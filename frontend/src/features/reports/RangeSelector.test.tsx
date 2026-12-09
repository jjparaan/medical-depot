import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { RangeSelector } from './RangeSelector'

describe('RangeSelector', () => {
  it('offers the configured day ranges and All time, with the current one pressed', () => {
    render(<RangeSelector rangeDays={[7, 30, 90]} value={30} onChange={vi.fn()} />)

    expect(screen.getByRole('group', { name: 'Period' })).toBeInTheDocument()
    expect(screen.getAllByRole('button').map((b) => b.textContent)).toEqual(['7 days', '30 days', '90 days', 'All time'])
    expect(screen.getByRole('button', { name: '30 days' })).toHaveAttribute('aria-pressed', 'true')
    expect(screen.getByRole('button', { name: '7 days' })).toHaveAttribute('aria-pressed', 'false')
    expect(screen.getByRole('button', { name: 'All time' })).toHaveAttribute('aria-pressed', 'false')
  })

  it('reports the choice as a number of days or "all"', async () => {
    const onChange = vi.fn()
    const user = userEvent.setup()
    render(<RangeSelector rangeDays={[14, 60]} value={14} onChange={onChange} />)

    await user.click(screen.getByRole('button', { name: '60 days' }))
    await user.click(screen.getByRole('button', { name: 'All time' }))

    expect(onChange.mock.calls).toEqual([[60], ['all']])
  })
})
