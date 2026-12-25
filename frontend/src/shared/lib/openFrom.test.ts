import { describe, expect, it } from 'vitest'
import { openingShift } from './openFrom'

const rect = (left: number, top: number, width: number, height: number) =>
  ({ left, top, width, height, right: left + width, bottom: top + height }) as DOMRect
const viewport = { width: 1000, height: 800 }
// Its centre is at (500, 300).
const dialog = rect(250, 100, 500, 400)

describe('openingShift', () => {
  it('points from the middle of the window to the button, at most 24 px', () => {
    expect(openingShift(rect(880, 290, 40, 20), dialog, viewport)).toEqual({ x: 24, y: 0 })
    expect(openingShift(rect(480, 0, 40, 20), dialog, viewport)).toEqual({ x: 0, y: -24 })
    const corner = openingShift(rect(780, 580, 40, 40), dialog, viewport)!
    expect(Math.hypot(corner.x, corner.y)).toBeCloseTo(24, 0)
  })

  it('goes no further than a button that is nearer', () => {
    expect(openingShift(rect(490, 300, 40, 20), dialog, viewport)).toEqual({ x: 10, y: 10 })
  })

  it('never starts below the bottom of the screen, which would show a scrollbar for a moment', () => {
    expect(openingShift(rect(480, 780, 40, 20), rect(250, 100, 500, 690), viewport)).toEqual({ x: 0, y: 10 })
    expect(openingShift(rect(480, 780, 40, 20), rect(250, 100, 500, 900), viewport)).toEqual({ x: 0, y: 0 })
  })

  it('is null for a button that is not on screen or has no size', () => {
    expect(openingShift(rect(0, -50, 40, 20), dialog, viewport)).toBeNull()
    expect(openingShift(rect(1100, 300, 40, 20), dialog, viewport)).toBeNull()
    expect(openingShift(rect(0, 0, 0, 0), dialog, viewport)).toBeNull()
  })
})
