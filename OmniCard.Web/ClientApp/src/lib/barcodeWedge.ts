import { useEffect, useRef } from 'react';

/**
 * Keyboard-wedge barcode scanners (USB / Bluetooth HID) "type" the code very fast and press Enter (or Tab). This
 * buffer tells such a burst from a person typing: it keeps characters only while each follows the last within
 * `maxGapMs`, and hands the code over on Enter/Tab when it is at least `minLength` long.
 */
export class WedgeBuffer {
  private chars = '';
  private last = 0;

  constructor(
    private readonly maxGapMs = 100,
    private readonly minLength = 6,
  ) {}

  /** A printable character typed at `time` (ms). A slow gap starts the buffer again from this character. */
  char(c: string, time: number) {
    if (this.chars && time - this.last > this.maxGapMs) this.chars = '';
    this.chars += c;
    this.last = time;
  }

  /** Enter/Tab at `time`: the scanned code when the buffer is a fast burst, else null. Empties the buffer. */
  end(time: number): string | null {
    const code = this.chars;
    const fresh = code.length > 0 && time - this.last <= this.maxGapMs;
    this.reset();
    return fresh && code.length >= this.minLength ? code : null;
  }

  reset() {
    this.chars = '';
    this.last = 0;
  }
}

const TEXT_INPUTS = new Set(['text', 'search', 'email', 'number', 'password', 'tel', 'url', 'date', 'datetime-local', 'month', 'time', 'week']);

/** Whether the key went to something the user types into (a text box, a dropdown, an editable area). */
export function isTypingTarget(target: EventTarget | null): boolean {
  if (!(target instanceof HTMLElement)) return false;
  if (target.isContentEditable) return true;
  if (target instanceof HTMLTextAreaElement || target instanceof HTMLSelectElement) return true;
  return target instanceof HTMLInputElement && TEXT_INPUTS.has(target.type);
}

/** Whether a dialog, menu or other modal is open: the page underneath shouldn't take scans then. */
function modalOpen(): boolean {
  return document.querySelector('.MuiModal-root:not(.MuiModal-hidden)') != null;
}

/**
 * Listens for barcode scans anywhere on the page, with no box focused: `onScan` gets each scanned code. Keys typed
 * into a text box, and anything while a dialog or menu is open, are left alone, so a person typing is never
 * interrupted. Enter/Tab that end a scan are swallowed (they would otherwise press the focused button).
 */
export function useBarcodeWedge(onScan: (code: string) => void, enabled = true) {
  const callback = useRef(onScan);
  callback.current = onScan;

  useEffect(() => {
    if (!enabled) return;
    const buffer = new WedgeBuffer();
    const onKey = (e: KeyboardEvent) => {
      if (e.ctrlKey || e.altKey || e.metaKey || isTypingTarget(e.target) || modalOpen()) {
        buffer.reset();
        return;
      }
      if (e.key === 'Enter' || e.key === 'Tab') {
        const code = buffer.end(e.timeStamp);
        if (code) {
          e.preventDefault();
          e.stopPropagation();
          callback.current(code);
        }
        return;
      }
      if (e.key.length === 1) buffer.char(e.key, e.timeStamp);
      else if (e.key !== 'Shift' && e.key !== 'CapsLock') buffer.reset();
    };
    window.addEventListener('keydown', onKey, true);
    return () => window.removeEventListener('keydown', onKey, true);
  }, [enabled]);
}
