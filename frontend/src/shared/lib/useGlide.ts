import { useLayoutEffect, useRef } from 'react'
import type { RefObject } from 'react'

/** The chosen pill or tab: a pressed button, the current link, or the label of the checked radio. */
const chosenItem = (group: HTMLElement | null) =>
  group?.querySelector("[aria-pressed='true'], [aria-current='page'], input:checked")?.closest<HTMLElement>('button, a, label') ?? null

/** Done once: left on, the attribute would play the glide again when the group is hidden and shown, as printing does. */
const glideEnded = (event: Event) => {
  // The end of the ::after is told to the item itself; what ends inside the item is not the glide.
  if (event.target === event.currentTarget) (event.currentTarget as HTMLElement).removeAttribute('data-glide')
}

/**
 * Lets the highlight of a group with one choice glide from the old choice to the new one. Give the group this ref and the
 * class `glide`. The highlight rests in the chosen item by CSS alone; here the new item is only told where to start from,
 * before the browser paints it. On another line, or with no choice before, it fades in instead (see "motion" in global.css).
 *
 * `startFrom` gives the href of the link that was left, for tabs that are drawn anew on the next page.
 */
export function useGlide<T extends HTMLElement>(value: string | number | null, startFrom?: () => string | null): RefObject<T | null> {
  const group = useRef<T>(null)
  const last = useRef<{ value: string | number | null; item: HTMLElement | null } | null>(null)

  // On every render: the items can come later than the choice, and only a changed choice moves anything.
  useLayoutEffect(() => {
    const item = chosenItem(group.current)
    let before = last.current
    last.current = { value, item }
    if (before === null) {
      const href = startFrom?.()
      if (!href) return
      before = { value: null, item: group.current?.querySelector<HTMLElement>(`a[href="${href}"]`) ?? null }
    }
    if (before.value === value || before.item === item) return
    before.item?.removeAttribute('data-glide')
    if (!item) return

    const from = before.item?.isConnected ? before.item.getBoundingClientRect() : null
    const to = item.getBoundingClientRect()
    const sameLine = from !== null && to.width > 0 && Math.abs(from.top - to.top) < to.height / 2
    if (sameLine) {
      item.style.setProperty('--glide-x', `${from.left - to.left}px`)
      item.style.setProperty('--glide-scale', String(from.width / to.width))
    }
    item.dataset.glide = sameLine ? 'move' : 'fade'
    // The same function each time, so an item never holds more than one of these.
    item.addEventListener('animationend', glideEnded)
  })

  return group
}
