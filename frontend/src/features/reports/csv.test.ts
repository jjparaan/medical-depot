import { afterEach, describe, expect, it, vi } from 'vitest'
import { csvCell, csvText, downloadCsv, toCsv } from './csv'
import { salesDay } from './reportsFixtures'
import { saleRows } from './salesCsv'

describe('csvCell', () => {
  it('leaves plain text alone and quotes what CSV needs quoted', () => {
    expect(csvCell('Paracetamol')).toBe('Paracetamol')
    expect(csvCell('a,b')).toBe('"a,b"')
    expect(csvCell('say "hi"')).toBe('"say ""hi"""')
    expect(csvCell('two\nlines')).toBe('"two\nlines"')
  })

  it.each(['=SUM(A1:A9)', '+1', '-1', '@cmd', '=HYPERLINK("http://x")'])(
    'prefixes text that starts like a formula (%s) with an apostrophe and quotes it',
    (text) => {
      expect(csvCell(text)).toBe(`"'${text.replace(/"/g, '""')}"`)
    },
  )

  it('only treats the first character as a formula marker', () => {
    expect(csvCell('1+1')).toBe('1+1')
    expect(csvCell(' =x')).toBe(' =x')
  })

  it('writes numbers as numbers, even negative ones', () => {
    expect(csvCell(-2)).toBe('-2')
    expect(csvCell(30)).toBe('30')
  })
})

describe('csvText', () => {
  it.each(['1234567890123', '0012345'])('marks digits (%s) as text, so a spreadsheet keeps every one', (digits) => {
    expect(csvCell(csvText(digits))).toBe(`"'${digits}"`)
  })

  it.each([
    ['1234567890123', `"'1234567890123"`],
    ['0012345', `"'0012345"`],
    ['GC-778', 'GC-778'],
  ])('writes the payment reference %s of a sale as %s', (reference, cell) => {
    const day = salesDay()
    day.sales = [{ ...day.sales[0], paymentReference: reference }]

    expect(toCsv(saleRows(day)).trimEnd().endsWith(`,${cell}`)).toBe(true)
  })
})

describe('toCsv', () => {
  it('starts with a UTF-8 byte order mark, separates rows with CRLF and keeps blank rows', () => {
    const text = toCsv([['Name', 'Count'], ['A', 1], [], ['B', 2]])

    expect(text.charCodeAt(0)).toBe(0xFEFF)
    expect(text.slice(1)).toBe('Name,Count\r\nA,1\r\n\r\nB,2\r\n')
  })
})

describe('downloadCsv', () => {
  afterEach(() => vi.restoreAllMocks())

  it('hands the browser a text/csv blob under the given file name', () => {
    const createObjectURL = vi.fn(() => 'blob:fake')
    const revokeObjectURL = vi.fn()
    Object.assign(URL, { createObjectURL, revokeObjectURL })
    let downloaded = ''
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
      downloaded = this.download
    })

    downloadCsv('top.csv', [['A'], [1]])

    expect(downloaded).toBe('top.csv')
    expect(createObjectURL).toHaveBeenCalledTimes(1)
    const blob = (createObjectURL.mock.calls[0] as unknown as [Blob])[0]
    expect(blob.type).toBe('text/csv;charset=utf-8')
    expect(revokeObjectURL).toHaveBeenCalledWith('blob:fake')
  })
})
