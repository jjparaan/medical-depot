import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useEffect, useId, useRef, useState } from 'react'
import { adminInquiriesApi } from './api'
import type { Inquiry } from './types'
import { splitErrors } from '@/shared/lib/formErrors'
import { formatDateTime } from '@/shared/lib/format'
import { notify } from '@/shared/lib/notify'

const FALLBACK_MESSAGE = 'Could not save the note. Please try again.'

/** A collapsible, append-only notes thread for one inquiry (any status), newest first, with a box to add a note. */
export function InquiryNotes({ inquiry }: { inquiry: Inquiry }) {
  const queryClient = useQueryClient()
  const panelId = useId()
  const [open, setOpen] = useState(false)
  const [text, setText] = useState('')
  const [message, setMessage] = useState<string | null>(null)
  const textArea = useRef<HTMLTextAreaElement>(null)
  const refocus = useRef(false)

  const add = useMutation({
    mutationFn: (note: string) => adminInquiriesApi.addNote(inquiry.id, note),
    onSuccess: async (_saved, sent) => {
      // Clear the box only if it still holds what was sent; anything typed since stays.
      setText((current) => (current.trim() === sent ? '' : current))
      refocus.current = true
      notify.success('Note added.')
      await queryClient.invalidateQueries({ queryKey: ['admin'] })
    },
    onError: (error) => {
      void queryClient.invalidateQueries({ queryKey: ['admin'] })
      setMessage(splitErrors(error, [], FALLBACK_MESSAGE).formMessage)
    },
  })

  // The box is disabled while the add is pending, so focus can only go back once it is enabled again.
  useEffect(() => {
    if (!add.isPending && refocus.current) {
      refocus.current = false
      textArea.current?.focus()
    }
  }, [add.isPending])

  const customer = inquiry.customerName
  const count = inquiry.notes.length
  const trimmed = text.trim()

  return (
    <div className="inquiry-notes">
      <div className="row">
        <button
          type="button"
          className="btn"
          aria-expanded={open}
          aria-controls={panelId}
          aria-label={`Notes (${count}) for ${customer}`}
          onClick={() => setOpen((previous) => !previous)}
        >
          Notes ({count})
        </button>
      </div>
      {open && (
        <div id={panelId} className="inquiry-notes__panel stack">
          {count === 0 ? (
            <p className="muted">No notes yet.</p>
          ) : (
            // A long history scrolls inside a short box instead of stretching the page; tabIndex lets keyboard users scroll it.
            <ul className="inquiry-notes__list" aria-label={`Notes for ${customer}`} tabIndex={0}>
              {inquiry.notes.map((note) => (
                <li key={note.id}>
                  <span className="inquiry-notes__text">{note.text}</span>
                  <span className="inquiry-notes__meta">
                    {note.authorName} · {formatDateTime(note.createdAt)}
                  </span>
                </li>
              ))}
            </ul>
          )}
          <form
            className="inquiry-notes__form"
            noValidate
            onSubmit={(event) => {
              event.preventDefault()
              if (trimmed === '' || add.isPending) return
              setMessage(null)
              add.mutate(trimmed)
            }}
          >
            <div className="field inquiry-notes__field">
              <label htmlFor={`${panelId}-text`} className="inquiry-notes__label">{`Note for ${customer}`}</label>
              <textarea
                id={`${panelId}-text`}
                ref={textArea}
                rows={2}
                placeholder="Add a note…"
                maxLength={1000}
                disabled={add.isPending}
                value={text}
                onChange={(event) => {
                  setText(event.target.value)
                  setMessage(null)
                }}
              />
            </div>
            <button
              type="submit"
              className="btn btn-primary"
              aria-label={`Add note for ${customer}`}
              disabled={trimmed === '' || add.isPending}
            >
              Add note
            </button>
            {message && (
              <div role="alert" className="alert alert--error inquiry-notes__error">
                {message}
              </div>
            )}
          </form>
        </div>
      )}
    </div>
  )
}
