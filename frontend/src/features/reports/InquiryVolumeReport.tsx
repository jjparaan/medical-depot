import { useQuery } from '@tanstack/react-query'
import { useState, type KeyboardEvent } from 'react'
import { reportsApi } from './api'
import { downloadCsv } from './csv'
import { FULL_WEEKDAYS, WEEKDAYS, averagePerBucket, countLabel, formatBucketLabel, rangeSlug, volumeHeadline } from './format'
import { ReportSection } from './ReportSection'
import type { InquiryVolume, RangeValue } from './types'

/** A bar's height as a share of the tallest one. A zero is a thin tick (the CSS gives it a minimum height), never an empty track. */
const heightOf = (count: number, max: number) => `${(count / max) * 100}%`

/** The first of the busiest buckets counted from the end: on a tie the most recent one, which is the one worth noticing. */
function peakIndex(counts: number[]): number {
  let best = 0
  counts.forEach((count, index) => {
    if (count >= counts[best]) best = index
  })
  return best
}

function Stat({ label, value, hint }: { label: string; value: string; hint?: string }) {
  return (
    <div className="vol-stat">
      <dt className="muted">{label}</dt>
      <dd>
        <span className="stat-value">{value}</span>
        {hint && <span className="muted"> {hint}</span>}
      </dd>
    </div>
  )
}

/**
 * Which column the reader is on, by hover, tap or the arrow keys; null when none. Leaving the chart or pressing Escape clears it,
 * and the readout then falls back to the busiest column, so it is never empty.
 */
function useActiveColumn(count: number, start: number) {
  const [active, setActive] = useState<number | null>(null)
  const onKeyDown = (event: KeyboardEvent<HTMLElement>) => {
    const from = active ?? start
    const next =
      event.key === 'ArrowRight' ? Math.min(from + 1, count - 1)
      : event.key === 'ArrowLeft' ? Math.max(from - 1, 0)
      : event.key === 'Home' ? 0
      : event.key === 'End' ? count - 1
      : event.key === 'Escape' ? null
      : undefined
    if (next === undefined) return
    event.preventDefault()
    setActive(next)
  }
  const handlers = (index: number) => ({ onMouseEnter: () => setActive(index), onClick: () => setActive(index) })
  return { active, clear: () => setActive(null), onKeyDown, handlers }
}

/** The line that names the column under the pointer; muted while it only repeats the busiest one. */
function Readout({ text, isDefault }: { text: string; isDefault: boolean }) {
  return <p className={`vol-readout${isDefault ? ' muted' : ''}`}>{text}</p>
}

function VolumeContent({ data, range }: { data: InquiryVolume; range: RangeValue }) {
  const unit = data.granularity === 'Day' ? 'day' : 'week'
  const counts = data.buckets.map((bucket) => bucket.count)
  const max = Math.max(...counts, 1)
  const peak = peakIndex(counts)
  const busiest = data.buckets[peak]
  const weekdayPeak = peakIndex(data.weekdays)
  const weekdayMax = Math.max(...data.weekdays, 1)
  const days = useActiveColumn(data.buckets.length, peak)
  const weekdays = useActiveColumn(7, weekdayPeak)

  // Every column that has inquiries is numbered when that cannot crowd (few columns, or few of them non-zero and all single digits).
  const nonZero = counts.filter((count) => count > 0).length
  const labelAll = data.buckets.length <= 16 || (nonZero <= 8 && max < 10)
  const labelAt = (index: number) => data.buckets[index] && formatBucketLabel(data.buckets[index].start, data.granularity)
  const middle = Math.floor((data.buckets.length - 1) / 2)
  const describe = (index: number) => `${labelAt(index)}: ${countLabel(counts[index], 'inquiry', 'inquiries')}`
  const dayReadout = days.active === null ? `Busiest ${unit}: ${labelAt(peak)}, ${countLabel(busiest.count, 'inquiry', 'inquiries')}` : describe(days.active)
  const weekdayDescribe = (index: number) => `${FULL_WEEKDAYS[index]}: ${countLabel(data.weekdays[index], 'inquiry', 'inquiries')}`
  const weekdayReadout =
    weekdays.active === null
      ? `Busiest weekday: ${FULL_WEEKDAYS[weekdayPeak]}, ${countLabel(data.weekdays[weekdayPeak], 'inquiry', 'inquiries')}`
      : weekdayDescribe(weekdays.active)

  return (
    <div className="stack">
      <p className="vol-headline">{volumeHeadline(data, range)}</p>

      <dl className="vol-stats">
        <Stat label={`Busiest ${unit}`} value={formatBucketLabel(busiest.start, data.granularity)} hint={countLabel(busiest.count, 'inquiry', 'inquiries')} />
        <Stat
          label="Busiest weekday"
          value={FULL_WEEKDAYS[weekdayPeak]}
          hint={`${data.weekdays[weekdayPeak]} of ${data.total}`}
        />
        <Stat label={`Average per ${unit}`} value={averagePerBucket(data.total, data.buckets.length)} />
      </dl>

      {/* On a wide screen the weekday chart sits beside the day chart; narrower, it goes under it at full width. */}
      <div className="vol-charts">
        <div>
          {/* Focusable, so the arrow keys can step through the columns; hovering or tapping a column does the same. */}
          <div
            className="vol-scroll"
            role="region"
            aria-label="Inquiries over time"
            tabIndex={0}
            onKeyDown={days.onKeyDown}
            onBlur={days.clear}
          >
            <div className="vol-plot">
              <span className="vol-ymax" aria-hidden="true">{max}</span>
              <ol
                className="vol-chart"
                style={{ gridTemplateColumns: `repeat(${data.buckets.length}, minmax(0.25rem, 1fr))` }}
                onMouseLeave={days.clear}
              >
                {data.buckets.map((bucket, index) => {
                  const isPeak = index === peak
                  return (
                    <li
                      key={bucket.start}
                      className={`vol-col${index === days.active ? ' vol-col--active' : ''}`}
                      aria-label={describe(index)}
                      {...days.handlers(index)}
                    >
                      <span
                        className={`vol-bar${bucket.count === 0 ? ' vol-bar--zero' : ''}${isPeak ? ' vol-bar--peak' : ''}`}
                        style={{ height: bucket.count === 0 ? undefined : heightOf(bucket.count, max) }}
                      >
                        {bucket.count > 0 && (isPeak || labelAll) && (
                          <span className="vol-value" aria-hidden="true">{bucket.count}</span>
                        )}
                      </span>
                    </li>
                  )
                })}
              </ol>
            </div>
            <div className="vol-xaxis" aria-hidden="true">
              <span>{labelAt(0)}</span>
              {data.buckets.length >= 9 && <span>{labelAt(middle)}</span>}
              {data.buckets.length > 1 && <span>{labelAt(data.buckets.length - 1)}</span>}
            </div>
          </div>
          <Readout text={dayReadout} isDefault={days.active === null} />
        </div>

        <div className="vol-weekdays">
          <h3>By weekday</h3>
          <ol className="vol-week" aria-label="Inquiries by weekday" onMouseLeave={weekdays.clear}>
            {data.weekdays.map((count, index) => (
              <li
                key={WEEKDAYS[index]}
                className={`vol-wcol${index === weekdays.active ? ' vol-col--active' : ''}`}
                aria-label={`${WEEKDAYS[index]}: ${countLabel(count, 'inquiry', 'inquiries')}`}
                {...weekdays.handlers(index)}
              >
                <span className="vol-wvalue" aria-hidden="true">{count}</span>
                <span className="vol-wtrack" aria-hidden="true">
                  <span
                    className={`vol-bar${count === 0 ? ' vol-bar--zero' : ''}${index === weekdayPeak && count > 0 ? ' vol-bar--peak' : ''}`}
                    style={{ height: count === 0 ? undefined : heightOf(count, weekdayMax) }}
                  />
                </span>
                <span className="vol-wday" aria-hidden="true">
                  <span className="vol-wday__short">{WEEKDAYS[index]}</span>
                  <span className="vol-wday__full">{FULL_WEEKDAYS[index]}</span>
                </span>
              </li>
            ))}
          </ol>
          <Readout text={weekdayReadout} isDefault={weekdays.active === null} />
        </div>
      </div>
    </div>
  )
}

/**
 * How many inquiries arrived: a one-sentence reading first (the total, up or down on the period before), then the busiest
 * day, busiest weekday and the average, then the days as columns with the busiest highlighted and the weekdays beneath.
 * Dates are Philippine time.
 */
export function InquiryVolumeReport({ range }: { range: RangeValue }) {
  const query = useQuery({ queryKey: ['admin', 'reports', 'inquiry-volume', range], queryFn: () => reportsApi.inquiryVolume(range) })

  return (
    <ReportSection
      id="inquiry-volume"
      title="Inquiry volume"
      intro="Inquiries received per day (up to 31 days) or per week (Monday start), in Philippine time. The first column can cover only part of a day or week."
      query={query}
      isEmpty={(data) => data.total === 0}
      emptyText="No inquiries in this period."
      onExport={(data) =>
        downloadCsv(`inquiry-volume-${rangeSlug(range)}.csv`, [
          ['Period start', 'Inquiries'],
          ...data.buckets.map((bucket) => [bucket.start, bucket.count]),
          [],
          ['Weekday', 'Inquiries'],
          ...data.weekdays.map((count, index) => [WEEKDAYS[index], count]),
        ])
      }
    >
      {(data) => <VolumeContent data={data} range={range} />}
    </ReportSection>
  )
}
