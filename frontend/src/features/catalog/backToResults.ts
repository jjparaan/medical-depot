/**
 * The shop list's filters (search, type, category, page) live in its query string. A product card passes that query
 * string to the product page through the router's navigation state, so the product URL stays clean and only a
 * visitor who came from the list gets a "Back to results" link.
 */
export type BackToResultsState = { fromList: string }

export function backToResultsState(search: string): BackToResultsState {
  return { fromList: search }
}

/**
 * The list's query string (for example "?q=syrup&page=2") saved by the card, or null when there are no filters to go
 * back to (a direct visit, or an unfiltered list, where "All products" already does the same thing).
 */
export function savedListSearch(state: unknown): string | null {
  if (typeof state !== 'object' || state === null || !('fromList' in state)) return null
  const { fromList } = state
  return typeof fromList === 'string' && fromList.startsWith('?') && fromList.length > 1 ? fromList : null
}
