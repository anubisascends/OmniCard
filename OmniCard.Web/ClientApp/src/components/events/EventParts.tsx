import { useMemo } from 'react';
import { Chip, Tooltip } from '@mui/material';
import EventIcon from '@mui/icons-material/Event';
import SyncProblemIcon from '@mui/icons-material/SyncProblem';
import { useTranslation } from 'react-i18next';
import type { EventAvailability, StoreEventDto, StoreEventStatus } from '../../api/types';
import { useFormatters } from '../../i18n/format';

const STATUS_COLORS: Record<StoreEventStatus, 'default' | 'info' | 'success' | 'warning'> = {
  Draft: 'default',
  Published: 'info',
  InProgress: 'warning',
  Completed: 'success',
  Cancelled: 'default',
};

export function EventStatusChip({ status }: { status: StoreEventStatus }) {
  const { t } = useTranslation();
  return (
    <Chip
      size="small"
      color={STATUS_COLORS[status]}
      variant={status === 'Draft' || status === 'Cancelled' ? 'outlined' : 'filled'}
      label={t(`events.status.${status}`)}
    />
  );
}

/** Where an event stands with Google Calendar; nothing for one that isn't copied there. */
export function EventSyncChip({ event }: { event: StoreEventDto }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  if (event.syncState === 'Off') return null;
  const failed = event.syncState === 'Failed';
  const hint = failed ? event.syncError : event.lastSyncedAt ? t('events.sync.syncedAt', { when: fmt.dateTime(event.lastSyncedAt) }) : '';
  return (
    <Tooltip title={hint ?? ''}>
      <Chip
        size="small"
        variant="outlined"
        color={failed ? 'warning' : 'default'}
        icon={failed ? <SyncProblemIcon /> : <EventIcon />}
        label={t(`events.sync.${event.syncState}`)}
      />
    </Tooltip>
  );
}

type Timed = { startsAt: string; endsAt: string; timeZone: string };

/** An event's times in the store's zone, wherever the browser is; the zone is named only when the browser's differs. */
export function useEventTimes() {
  const fmt = useFormatters();
  return useMemo(() => {
    const here = Intl.DateTimeFormat().resolvedOptions().timeZone;
    const zoned = (zone: string): Intl.DateTimeFormatOptions => ({
      timeZone: zone,
      ...(zone === here ? {} : { timeZoneName: 'short' }),
    });
    const at = (when: string | null | undefined, zone: string) =>
      fmt.dateTime(when, { weekday: 'short', month: 'short', day: 'numeric', hour: 'numeric', minute: '2-digit', ...zoned(zone) });
    const dayIn = (when: string, zone: string) => fmt.date(when, { dateStyle: 'short', timeZone: zone });
    return {
      at,
      /** "Fri, Jan 1, 6:00 PM – 10:00 PM". */
      range: ({ startsAt, endsAt, timeZone }: Timed) => {
        const sameDay = dayIn(startsAt, timeZone) === dayIn(endsAt, timeZone);
        const start = fmt.dateTime(startsAt, {
          weekday: 'short', month: 'short', day: 'numeric', hour: 'numeric', minute: '2-digit', timeZone,
        });
        const end = sameDay ? fmt.dateTime(endsAt, { hour: 'numeric', minute: '2-digit', ...zoned(timeZone) }) : at(endsAt, timeZone);
        return `${start} – ${end}`;
      },
    };
  }, [fmt]);
}

/** "Unlimited", "3 spots left", "Full · join the waitlist" or "Full". */
export function useAvailability() {
  const { t } = useTranslation();
  return (e: { availability: EventAvailability; spotsLeft?: number | null }) =>
    t(`events.availability.${e.availability}`, { count: e.spotsLeft ?? 0 });
}
