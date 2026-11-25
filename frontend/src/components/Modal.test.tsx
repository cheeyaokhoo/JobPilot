import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { StrictMode, useState } from 'react'
import { describe, expect, it, vi } from 'vitest'
import { isOpenedAsModal } from '../test/dialogPolyfill'
import Modal from './Modal'

function SingleModalHarness({ dismissible = true, onClose }: { dismissible?: boolean; onClose?: () => void }) {
  const [open, setOpen] = useState(false)
  return (
    <>
      <button type="button" onClick={() => setOpen(true)}>
        Open
      </button>
      <button type="button">Background action</button>
      {open && (
        <Modal
          title="Example dialog"
          dismissible={dismissible}
          onClose={() => {
            onClose?.()
            setOpen(false)
          }}
        >
          <input aria-label="First field" />
          <button type="button">Middle</button>
          <button type="button">Last</button>
        </Modal>
      )}
    </>
  )
}

function openSingle(props: Parameters<typeof SingleModalHarness>[0] = {}) {
  render(<SingleModalHarness {...props} />)
  const trigger = screen.getByRole('button', { name: 'Open' })
  trigger.focus()
  fireEvent.click(trigger)
  return { trigger, dialog: screen.getByRole('dialog', { name: 'Example dialog' }) as HTMLDialogElement }
}

describe('Modal', () => {
  it('opens as a native modal dialog and moves focus to the first control', () => {
    const { dialog } = openSingle()

    expect(isOpenedAsModal(dialog)).toBe(true)
    expect(document.activeElement).toBe(within(dialog).getByLabelText('First field'))
  })

  it('wraps Tab from the last control back to the first', () => {
    const { dialog } = openSingle()
    const last = within(dialog).getByRole('button', { name: 'Last' })
    last.focus()

    fireEvent.keyDown(last, { key: 'Tab' })

    expect(document.activeElement).toBe(within(dialog).getByLabelText('First field'))
  })

  it('wraps Shift+Tab from the first control to the last', () => {
    const { dialog } = openSingle()
    const first = within(dialog).getByLabelText('First field')

    fireEvent.keyDown(first, { key: 'Tab', shiftKey: true })

    expect(document.activeElement).toBe(within(dialog).getByRole('button', { name: 'Last' }))
  })

  it('pulls focus back inside if it is somewhere else when Tab is pressed', () => {
    const { dialog } = openSingle()
    // Simulates focus having escaped (e.g. programmatically) to the dialog element itself.
    dialog.focus()

    fireEvent.keyDown(dialog, { key: 'Tab' })

    expect(dialog.contains(document.activeElement)).toBe(true)
    expect(document.activeElement).not.toBe(screen.getByRole('button', { name: 'Background action' }))
  })

  it('closes on Escape when dismissible and restores focus to the opener', () => {
    const onClose = vi.fn()
    const { trigger, dialog } = openSingle({ onClose })

    fireEvent.keyDown(within(dialog).getByLabelText('First field'), { key: 'Escape' })

    expect(onClose).toHaveBeenCalledTimes(1)
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(document.activeElement).toBe(trigger)
  })

  it('closes on a backdrop click when dismissible, but not on clicks inside the panel', () => {
    const onClose = vi.fn()
    const { dialog } = openSingle({ onClose })

    fireEvent.mouseDown(within(dialog).getByRole('button', { name: 'Middle' }))
    fireEvent.click(within(dialog).getByRole('button', { name: 'Middle' }))
    expect(onClose).not.toHaveBeenCalled()

    // Press inside the panel and release on the backdrop (a drag) is not a dismissal.
    fireEvent.mouseDown(within(dialog).getByLabelText('First field'))
    fireEvent.click(dialog)
    expect(onClose).not.toHaveBeenCalled()

    fireEvent.mouseDown(dialog)
    fireEvent.click(dialog)
    expect(onClose).toHaveBeenCalledTimes(1)
  })

  it('ignores Escape, backdrop clicks and native cancel when not dismissible', () => {
    const onClose = vi.fn()
    const { dialog } = openSingle({ dismissible: false, onClose })
    const cancel = new Event('cancel', { cancelable: true })

    fireEvent.keyDown(within(dialog).getByLabelText('First field'), { key: 'Escape' })
    fireEvent.mouseDown(dialog)
    fireEvent.click(dialog)
    fireEvent(dialog, cancel)

    expect(onClose).not.toHaveBeenCalled()
    expect(cancel.defaultPrevented).toBe(true)
    expect(dialog.open).toBe(true)
  })

  it('reopens a non-dismissible dialog if the browser closes it on its own', async () => {
    const onClose = vi.fn()
    const { dialog } = openSingle({ dismissible: false, onClose })

    dialog.close()

    await waitFor(() => expect(isOpenedAsModal(dialog)).toBe(true))
    expect(onClose).not.toHaveBeenCalled()
  })

  it('treats a browser-initiated close of a dismissible dialog as a dismissal', async () => {
    const onClose = vi.fn()
    const { dialog } = openSingle({ onClose })

    dialog.close()

    await waitFor(() => expect(onClose).toHaveBeenCalledTimes(1))
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  it('stays open under StrictMode, whose dev remount closes and reopens the dialog', async () => {
    const onClose = vi.fn()
    render(
      <StrictMode>
        <Modal title="Strict" onClose={onClose}>
          <button type="button">Inside</button>
        </Modal>
      </StrictMode>,
    )
    const dialog = screen.getByRole('dialog', { name: 'Strict' }) as HTMLDialogElement

    // Let the queued "close" event from the simulated unmount run.
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 10))
    })

    expect(onClose).not.toHaveBeenCalled()
    expect(isOpenedAsModal(dialog)).toBe(true)
  })

  it('prevents Escape from reaching the page behind it', () => {
    const pageListener = vi.fn()
    document.addEventListener('keydown', pageListener)
    try {
      const { dialog } = openSingle()
      fireEvent.keyDown(within(dialog).getByLabelText('First field'), { key: 'Escape' })
      expect(pageListener).not.toHaveBeenCalled()
    } finally {
      document.removeEventListener('keydown', pageListener)
    }
  })

  it('leaves focus in a valid place when the opener no longer exists', () => {
    function RemovesOpener() {
      const [state, setState] = useState<'idle' | 'open' | 'done'>('idle')
      return (
        <>
          {state === 'idle' && (
            <button type="button" onClick={() => setState('open')}>
              Open once
            </button>
          )}
          {state === 'open' && (
            <Modal title="Temporary" onClose={() => setState('done')}>
              <button type="button" onClick={() => setState('done')}>
                Finish
              </button>
            </Modal>
          )}
        </>
      )
    }
    render(<RemovesOpener />)
    const opener = screen.getByRole('button', { name: 'Open once' })
    opener.focus()
    fireEvent.click(opener)
    // The opener is replaced while the dialog is open.
    expect(opener.isConnected).toBe(false)

    fireEvent.click(screen.getByRole('button', { name: 'Finish' }))

    expect(screen.queryByRole('dialog')).toBeNull()
    expect(document.activeElement).toBe(document.body)
  })
})

describe('stacked modals', () => {
  function SiblingStack({ onCloseOuter, onCloseInner }: { onCloseOuter: () => void; onCloseInner: () => void }) {
    const [inner, setInner] = useState(false)
    return (
      <>
        <Modal title="Outer" onClose={onCloseOuter}>
          <button type="button" onClick={() => setInner(true)}>
            Open inner
          </button>
        </Modal>
        {inner && (
          <Modal
            title="Inner"
            onClose={() => {
              onCloseInner()
              setInner(false)
            }}
          >
            <button type="button">Inner action</button>
          </Modal>
        )}
      </>
    )
  }

  it('closes only the topmost sibling dialog on Escape and returns focus to the outer one', () => {
    const onCloseOuter = vi.fn()
    const onCloseInner = vi.fn()
    render(<SiblingStack onCloseOuter={onCloseOuter} onCloseInner={onCloseInner} />)
    const openInner = screen.getByRole('button', { name: 'Open inner' })
    openInner.focus()
    fireEvent.click(openInner)
    const inner = screen.getByRole('dialog', { name: 'Inner' })
    expect(document.activeElement).toBe(within(inner).getByRole('button', { name: 'Inner action' }))

    fireEvent.keyDown(document.activeElement!, { key: 'Escape' })

    expect(onCloseInner).toHaveBeenCalledTimes(1)
    expect(onCloseOuter).not.toHaveBeenCalled()
    expect(screen.getByRole('dialog', { name: 'Outer' })).toBeTruthy()
    expect(document.activeElement).toBe(openInner)
  })

  it('closes only the innermost dialog when dialogs are nested in the DOM', () => {
    const onCloseOuter = vi.fn()
    const onCloseInner = vi.fn()
    render(
      <Modal title="Outer" onClose={onCloseOuter}>
        <Modal title="Inner" onClose={onCloseInner}>
          <button type="button">Inner action</button>
        </Modal>
      </Modal>,
    )

    fireEvent.keyDown(screen.getByRole('button', { name: 'Inner action' }), { key: 'Escape' })

    expect(onCloseInner).toHaveBeenCalledTimes(1)
    expect(onCloseOuter).not.toHaveBeenCalled()
  })
})
