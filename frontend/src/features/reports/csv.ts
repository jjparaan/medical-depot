/** `asText` marks text that a spreadsheet would otherwise read as something else. */
export type CsvCell = string | number | { asText: string }

/** Text of digits only (a reference number) kept as text: read as a number it loses leading zeros and shows as 1.23E+12. */
export const csvText = (text: string): CsvCell => (/^\d+$/.test(text) ? { asText: text } : text)

/**
 * One cell, quoted where CSV needs it. Product and customer names are user-supplied text, so text that starts with
 * = + - or @ (which a spreadsheet would run as a formula) gets a leading apostrophe and quotes, as does text marked with
 * `csvText`. Numbers are written as they are.
 */
export function csvCell(value: CsvCell): string {
  if (typeof value === 'number') return String(value)
  const marked = typeof value !== 'string' || /^[=+\-@]/.test(value)
  const raw = typeof value === 'string' ? value : value.asText
  const text = marked ? `'${raw}` : raw
  return marked || /[",\r\n]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text
}

const BOM = '\uFEFF'

/** UTF-8 with a byte order mark (so Excel reads accents and pesos correctly), CRLF between rows. An empty row is a blank line. */
export function toCsv(rows: CsvCell[][]): string {
  return BOM + rows.map((row) => row.map(csvCell).join(',')).join('\r\n') + '\r\n'
}

/** Saves the rows as a file in the browser; nothing is sent to the server. */
export function downloadCsv(filename: string, rows: CsvCell[][]): void {
  const url = URL.createObjectURL(new Blob([toCsv(rows)], { type: 'text/csv;charset=utf-8' }))
  const link = document.createElement('a')
  link.href = url
  link.download = filename
  document.body.appendChild(link)
  link.click()
  link.remove()
  URL.revokeObjectURL(url)
}
