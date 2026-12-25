/** A window starts at most this far from its place. */
const MAX_SHIFT = 24

/**
 * How far from its place a window starts so that it seems to come from its button, or null when there is no button to be
 * seen. It never starts below the bottom of the screen: that would show a scrollbar for a moment.
 */
export function openingShift(opener: DOMRect, dialog: DOMRect, viewport: { width: number; height: number }): { x: number; y: number } | null {
  const seen = opener.width > 0 && opener.height > 0 && opener.right > 0 && opener.bottom > 0 && opener.left < viewport.width && opener.top < viewport.height
  if (!seen) return null
  const x = opener.left + opener.width / 2 - (dialog.left + dialog.width / 2)
  const y = opener.top + opener.height / 2 - (dialog.top + dialog.height / 2)
  const part = Math.min(1, MAX_SHIFT / Math.max(1, Math.hypot(x, y)))
  const room = Math.max(0, viewport.height - dialog.bottom)
  return { x: Math.round(x * part), y: Math.min(Math.round(y * part), room) }
}
