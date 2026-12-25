import { afterEach, describe, expect, it, vi } from 'vitest'
import { shrinkPhoto, UnreadablePhoto } from './shrinkPhoto'

const file = new File(['x'], 'photo.jpg', { type: 'image/jpeg' })

/** jsdom has no image decoding or canvas, so both are faked. `sizes` are the byte sizes of successive JPEG attempts. */
function fakeBrowser(width: number, height: number, sizes: number[] = [100]) {
  const bitmap = { width, height, close: vi.fn() }
  const decode = vi.fn().mockResolvedValue(bitmap)
  vi.stubGlobal('createImageBitmap', decode)
  const steps: string[] = []
  const context = {
    fillStyle: '',
    fillRect: vi.fn(function (this: { fillStyle: string }, x: number, y: number, w: number, h: number) {
      steps.push(`fill ${this.fillStyle} ${x} ${y} ${w} ${h}`)
    }),
    drawImage: vi.fn((_image: unknown, x: number, y: number, w: number, h: number) => {
      steps.push(`draw ${x} ${y} ${w} ${h}`)
    }),
  }
  vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockReturnValue(context as unknown as CanvasRenderingContext2D)
  const asked: { type?: string; quality?: number; width: number; height: number }[] = []
  vi.spyOn(HTMLCanvasElement.prototype, 'toBlob').mockImplementation(function (this: HTMLCanvasElement, done, type, quality) {
    asked.push({ type, quality: quality as number, width: this.width, height: this.height })
    done(new Blob([new Uint8Array(sizes[Math.min(asked.length, sizes.length) - 1])], { type }))
  })
  return { decode, bitmap, steps, asked }
}

afterEach(() => vi.unstubAllGlobals())

describe('shrinkPhoto', () => {
  it('draws a large picture at 1200px on its long side, upright, as a JPEG at 0.85', async () => {
    const { decode, bitmap, steps, asked } = fakeBrowser(4000, 3000)

    const blob = await shrinkPhoto(file)

    expect(decode).toHaveBeenCalledWith(file, { imageOrientation: 'from-image' })
    expect(asked).toEqual([{ type: 'image/jpeg', quality: 0.85, width: 1200, height: 900 }])
    expect(steps).toEqual(['fill #fff 0 0 1200 900', 'draw 0 0 1200 900']) // white first, then the picture
    expect(blob.type).toBe('image/jpeg')
    expect(bitmap.close).toHaveBeenCalled()
  })

  it('never enlarges a small picture', async () => {
    const { asked } = fakeBrowser(800, 600)

    await shrinkPhoto(file)

    expect(asked[0]).toMatchObject({ width: 800, height: 600 })
  })

  it('lowers the quality until the picture is at most 1 MB', async () => {
    const { asked } = fakeBrowser(800, 600, [1_048_577, 1_048_577, 1_048_577, 1_048_576])

    const blob = await shrinkPhoto(file)

    expect(asked.map((a) => a.quality)).toEqual([0.85, 0.75, 0.65, 0.55])
    expect(blob.size).toBe(1_048_576)
  })

  it('gives up with UnreadablePhoto when no quality fits', async () => {
    fakeBrowser(800, 600, [1_048_577])

    await expect(shrinkPhoto(file)).rejects.toBeInstanceOf(UnreadablePhoto)
  })

  it('throws UnreadablePhoto for a picture the browser cannot open', async () => {
    fakeBrowser(800, 600).decode.mockRejectedValue(new Error('not an image'))

    await expect(shrinkPhoto(file)).rejects.toBeInstanceOf(UnreadablePhoto)
  })
})
