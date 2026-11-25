import {
  useEffect,
  useId,
  useLayoutEffect,
  useRef,
  type KeyboardEvent,
  type MouseEvent,
  type ReactNode,
  type RefObject,
  type SyntheticEvent,
} from 'react'

interface ModalProps {
  title: string
  onClose: () => void
  children: ReactNode
  /**
   * When false, Escape and backdrop clicks do nothing. Use it while a request is
   * in flight, or for content that must only be closed by an explicit action.
   */
  dismissible?: boolean
  /** Optional text announced with the title (wired to aria-describedby). */
  description?: ReactNode
  /** Element to focus when the dialog opens. Defaults to the first focusable control. */
  initialFocusRef?: RefObject<HTMLElement | null>
}

const FOCUSABLE_SELECTOR = [
  'a[href]',
  'button:not([disabled])',
  'input:not([disabled]):not([type="hidden"])',
  'select:not([disabled])',
  'textarea:not([disabled])',
  '[tabindex]:not([tabindex="-1"])',
].join(',')

function focusableElements(container: HTMLElement): HTMLElement[] {
  return Array.from(container.querySelectorAll<HTMLElement>(FOCUSABLE_SELECTOR)).filter(
    (element) => !element.hasAttribute('hidden') && element.getAttribute('aria-hidden') !== 'true',
  )
}

/**
 * Accessible modal built on the native <dialog> element opened with showModal().
 * The browser renders it in the top layer and makes the rest of the page inert,
 * so the background cannot be clicked or focused. On top of that this component:
 * - moves focus in on open and restores it to the opener on close/unmount;
 * - wraps Tab / Shift+Tab inside the dialog;
 * - handles Escape on the dialog itself (only the topmost dialog receives it)
 *   and never lets the browser close a dialog on its own;
 * - treats a click on the backdrop as dismissal only when `dismissible` is true.
 */
export default function Modal({
  title,
  onClose,
  children,
  dismissible = true,
  description,
  initialFocusRef,
}: ModalProps) {
  const titleId = useId()
  const descriptionId = useId()
  const dialogRef = useRef<HTMLDialogElement>(null)
  const pointerDownOnBackdrop = useRef(false)
  const unmounting = useRef(false)

  // Keep the latest props for native event handlers without re-running the open effect.
  const latest = useRef({ onClose, dismissible })
  useEffect(() => {
    latest.current = { onClose, dismissible }
  })

  useLayoutEffect(() => {
    const dialog = dialogRef.current
    if (!dialog) return
    const opener = document.activeElement instanceof HTMLElement ? document.activeElement : null
    unmounting.current = false

    if (!dialog.open) dialog.showModal()
    const target = initialFocusRef?.current ?? focusableElements(dialog)[0] ?? dialog
    target.focus()

    return () => {
      unmounting.current = true
      if (dialog.open) dialog.close()
      // Return focus to whatever opened the dialog, if it still exists.
      if (opener?.isConnected) opener.focus()
    }
    // Open exactly once per mount; initialFocusRef is read at open time only.
  }, [])

  function handleKeyDown(event: KeyboardEvent<HTMLDialogElement>) {
    const dialog = dialogRef.current
    if (!dialog) return

    if (event.key === 'Escape') {
      // Handle Escape here instead of the browser's cancel behaviour, and stop it
      // so an outer dialog never also reacts to the same key press.
      event.preventDefault()
      event.stopPropagation()
      if (dismissible) onClose()
      return
    }

    if (event.key !== 'Tab') return
    const focusable = focusableElements(dialog)
    if (focusable.length === 0) {
      event.preventDefault()
      dialog.focus()
      return
    }
    const first = focusable[0]
    const last = focusable[focusable.length - 1]
    const active = document.activeElement
    if (event.shiftKey && (active === first || active === dialog || !dialog.contains(active))) {
      event.preventDefault()
      last.focus()
    } else if (!event.shiftKey && (active === last || !dialog.contains(active))) {
      event.preventDefault()
      first.focus()
    }
  }

  // The browser may still raise "cancel" (e.g. close requests other than Escape).
  // Never let it close the dialog natively; dismissal is always decided here.
  function handleCancel(event: SyntheticEvent<HTMLDialogElement>) {
    event.preventDefault()
    if (latest.current.dismissible) latest.current.onClose()
  }

  // If the browser closes the dialog anyway while React still renders it,
  // reopen a non-dismissible dialog, or treat it as a dismissal otherwise.
  // The "close" event is queued asynchronously, so ignore stale events that arrive
  // after the dialog has already been reopened (e.g. StrictMode's dev remount).
  function handleNativeClose() {
    const dialog = dialogRef.current
    if (!dialog || unmounting.current || dialog.open) return
    if (latest.current.dismissible) latest.current.onClose()
    else if (!dialog.open) dialog.showModal()
  }

  // A click whose target is the <dialog> element itself landed on the backdrop,
  // because all content lives inside the inner panel.
  function handleMouseDown(event: MouseEvent<HTMLDialogElement>) {
    pointerDownOnBackdrop.current = event.target === event.currentTarget
    // Keep focus on the current control instead of moving it to the dialog element.
    if (pointerDownOnBackdrop.current) event.preventDefault()
  }

  function handleClick(event: MouseEvent<HTMLDialogElement>) {
    const onBackdrop = event.target === event.currentTarget && pointerDownOnBackdrop.current
    pointerDownOnBackdrop.current = false
    if (onBackdrop && dismissible) onClose()
  }

  return (
    <dialog
      ref={dialogRef}
      aria-labelledby={titleId}
      aria-describedby={description ? descriptionId : undefined}
      tabIndex={-1}
      onKeyDown={handleKeyDown}
      onCancel={handleCancel}
      onClose={handleNativeClose}
      onMouseDown={handleMouseDown}
      onClick={handleClick}
      className="m-auto max-h-[90vh] w-[calc(100%-2rem)] max-w-md overflow-y-auto rounded-2xl bg-white p-0 text-slate-900 shadow-xl outline-none backdrop:bg-slate-900/40"
    >
      <div className="p-6">
        <h2 id={titleId} className="text-lg font-semibold tracking-tight text-slate-900">
          {title}
        </h2>
        {description && (
          <div id={descriptionId} className="mt-2 text-sm leading-6 text-slate-600">
            {description}
          </div>
        )}
        <div className="mt-4">{children}</div>
      </div>
    </dialog>
  )
}
