export type CsvCell = string | number

/**
 * One cell, quoted where CSV needs it. Product and customer names are user-supplied text, so text that starts with
 * = + - or @ (which a spreadsheet would run as a formula) gets a leading apostrophe and quotes. Numbers are written as they are.
 */
export function csvCell(value: CsvCell): string {
  if (typeof value === 'number') return String(value)
  const formula = /^[=+\-@]/.test(value)
  const text = formula ? `'${value}` : value
  return formula || /[",\r\n]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text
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
