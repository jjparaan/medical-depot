import { useId, useState } from 'react'
import { areaLabel } from './areas'
import type { AuditEntry } from './types'
import { formatDateTime } from '@/shared/lib/format'

const none = <span className="muted">none</span>
const value = (text: string | null) => (text === null || text === '' ? none : text)

/** Who did it: the account's name, or "Unknown" when there is none (a failed sign-in also shows the username that was tried). */
function person(entry: AuditEntry): string {
  if (entry.actorName) return entry.actorName
  return entry.username ? `Unknown ("${entry.username}")` : 'Unknown'
}

/** One audit entry. An entry with changes or sign-in details gets a Details button; any other entry is plain. */
export function AuditEntryRow({ entry }: { entry: AuditEntry }) {
  const [open, setOpen] = useState(false)
  const panelId = useId()
  const hasSignIn = entry.username !== null || entry.ipAddress !== null
  const expandable = entry.changes.length > 0 || hasSignIn

  return (
    <li className="card audit-row">
      <div className="audit-row__meta">
        <time dateTime={entry.at}>{formatDateTime(entry.at)}</time>
        <span className="badge">{areaLabel(entry.area)}</span>
      </div>
      <p className="audit-row__summary">{entry.summary}</p>
      <p className="audit-row__person muted">{person(entry)}</p>
      {expandable && (
        <button
          type="button"
          className="btn audit-row__toggle"
          aria-expanded={open}
          aria-controls={open ? panelId : undefined}
          aria-label={`Details for ${entry.summary}`}
          onClick={() => setOpen((previous) => !previous)}
        >
          Details
        </button>
      )}
      {expandable && open && (
        <div id={panelId} className="audit-row__details">
          {hasSignIn && (
            <dl className="audit-facts">
              {entry.username !== null && (
                <div>
                  <dt>Username</dt>
                  <dd>{entry.username}</dd>
                </div>
              )}
              {entry.ipAddress !== null && (
                <div>
                  <dt>IP address</dt>
                  <dd>{entry.ipAddress}</dd>
                </div>
              )}
            </dl>
          )}
          {entry.changes.length > 0 && (
            <table className="audit-table" aria-label={`Changes to ${entry.summary}`}>
              <thead>
                <tr>
                  <th scope="col">Field</th>
                  <th scope="col">Before</th>
                  <th scope="col">After</th>
                </tr>
              </thead>
              <tbody>
                {entry.changes.map((change, index) => (
                  <tr key={`${change.field}-${index}`}>
                    <th scope="row">{change.field}</th>
                    <td data-label="Before">{value(change.before)}</td>
                    <td data-label="After">{value(change.after)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      )}
    </li>
  )
}
