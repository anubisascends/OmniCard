import { useEffect } from 'react';

const EVENTS = ['pointerdown', 'pointermove', 'keydown', 'wheel', 'touchstart'] as const;

/**
 * Calls `onIdle` after `minutes` without any input (0 = never). Used on a register: whoever is signed in is signed out
 * back to the PIN pad when the counter is left alone.
 */
export function useIdleLock(minutes: number, enabled: boolean, onIdle: () => void) {
  useEffect(() => {
    if (!enabled || minutes <= 0) return;
    let timer = window.setTimeout(onIdle, minutes * 60_000);
    let last = Date.now();
    const reset = () => {
      // Pointer moves fire constantly: restarting the timer once a second is plenty.
      const now = Date.now();
      if (now - last < 1000) return;
      last = now;
      window.clearTimeout(timer);
      timer = window.setTimeout(onIdle, minutes * 60_000);
    };
    for (const e of EVENTS) window.addEventListener(e, reset, { passive: true });
    return () => {
      window.clearTimeout(timer);
      for (const e of EVENTS) window.removeEventListener(e, reset);
    };
  }, [minutes, enabled, onIdle]);
}
