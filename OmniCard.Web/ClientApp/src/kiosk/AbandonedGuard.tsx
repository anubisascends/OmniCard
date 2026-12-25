import { useIdle } from './useIdle';

/** Closes a form nobody finishes, with what was typed in it: by default after 90 seconds without a touch. */
export function AbandonedGuard({ afterMs = 90_000, onAbandoned }: { afterMs?: number; onAbandoned: () => void }) {
  useIdle({ warnAfterMs: afterMs, graceSeconds: 0, pingEveryMs: Infinity, onPing: () => undefined, onExpire: onAbandoned });
  return null;
}
