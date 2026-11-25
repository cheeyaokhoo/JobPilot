// jsdom (v31) ships HTMLDialogElement without show()/showModal()/close().
// This minimal stand-in lets components that use the native <dialog> element
// run under test. It does NOT emulate the browser's top layer or background
// inertness; those are verified in a real browser. Tests can use
// isOpenedAsModal() to check that a dialog was opened with showModal().

const modalDialogs = new WeakSet<HTMLDialogElement>()

export function isOpenedAsModal(dialog: HTMLDialogElement): boolean {
  return dialog.open && modalDialogs.has(dialog)
}

export function installDialogPolyfill(): void {
  const proto = HTMLDialogElement.prototype

  if (!Object.getOwnPropertyDescriptor(proto, 'open')) {
    Object.defineProperty(proto, 'open', {
      configurable: true,
      get(this: HTMLDialogElement) {
        return this.hasAttribute('open')
      },
      set(this: HTMLDialogElement, value: boolean) {
        if (value) this.setAttribute('open', '')
        else this.removeAttribute('open')
      },
    })
  }

  if (typeof proto.showModal !== 'function') {
    proto.showModal = function showModal(this: HTMLDialogElement) {
      if (this.open) throw new DOMException('The dialog is already open.', 'InvalidStateError')
      this.setAttribute('open', '')
      modalDialogs.add(this)
    }
  }

  if (typeof proto.show !== 'function') {
    proto.show = function show(this: HTMLDialogElement) {
      this.setAttribute('open', '')
    }
  }

  if (typeof proto.close !== 'function') {
    proto.close = function close(this: HTMLDialogElement, returnValue?: string) {
      if (!this.open) return
      if (returnValue !== undefined) this.returnValue = returnValue
      this.removeAttribute('open')
      modalDialogs.delete(this)
      // Browsers queue the "close" event as a task rather than firing it synchronously.
      setTimeout(() => this.dispatchEvent(new Event('close')), 0)
    }
  }
}
