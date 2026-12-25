import { useEffect, useRef, useState } from 'react';

const EVENTS = ['pointerdown', 'keydown', 'wheel', 'touchmove'] as const;

/**
 * Watches for someone who walked away. After `warnAfterMs` without a touch, key or scroll, `left` counts down
 * `graceSeconds` (null before that) and then `onExpire` runs once. While they're active, `onPing` runs at most every
 * `pingEveryMs` to keep the server's own timer going. `stay` answers the warning.
 */
export function useIdle({
  warnAfterMs,
  graceSeconds,
  pingEveryMs,
  onPing,
  onExpire,
}: {
  warnAfterMs: number;
  graceSeconds: number;
  pingEveryMs: number;
  onPing: () => void;
  onExpire: () => void;
}) {
  const lastActivity = useRef(Date.now());
  const lastPing = useRef(Date.now());
  const expired = useRef(false);
  const [left, setLeft] = useState<number | null>(null);
  const handlers = useRef({ onPing, onExpire });
  handlers.current = { onPing, onExpire };

  useEffect(() => {
    const touch = () => {
      lastActivity.current = Date.now();
    };
    EVENTS.forEach((e) => window.addEventListener(e, touch, { passive: true }));
    const timer = window.setInterval(() => {
      const now = Date.now();
      const idleMs = now - lastActivity.current;
      if (idleMs >= warnAfterMs) {
        const seconds = graceSeconds - Math.floor((idleMs - warnAfterMs) / 1000);
        if (seconds > 0) setLeft(seconds);
        else if (!expired.current) {
          expired.current = true;
          setLeft(null);
          handlers.current.onExpire();
        }
        return;
      }
      expired.current = false;
      setLeft(null);
      if (lastActivity.current > lastPing.current && now - lastPing.current >= pingEveryMs) {
        lastPing.current = now;
        handlers.current.onPing();
      }
    }, 1000);
    return () => {
      EVENTS.forEach((e) => window.removeEventListener(e, touch));
      window.clearInterval(timer);
    };
  }, [warnAfterMs, graceSeconds, pingEveryMs]);

  const stay = () => {
    lastActivity.current = lastPing.current = Date.now();
    setLeft(null);
    handlers.current.onPing();
  };
  return { left, stay };
}
