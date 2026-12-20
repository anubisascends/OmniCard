import { Chip, Tooltip } from '@mui/material';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useEffect, useState } from 'react';
import type { CustomerHoldActionResultDto, CustomerHoldDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { durationParts, holdTime } from '../../lib/customerHolds';

/** `t` from `useTranslation`, passed to helpers. */
export type Translate = (key: string, options?: Record<string, unknown>) => string;

/** "2d 4h" / "3h 20m" / "12m". */
export function durationText(t: Translate, ms: number): string {
  const { days, hours, minutes } = durationParts(ms);
  if (days > 0) return t('sales.holds.time.days', { days, hours });
  if (hours > 0) return t('sales.holds.time.hours', { hours, minutes });
  return t('sales.holds.time.minutes', { minutes });
}

/** Re-renders every minute, so time left stays current on screen. */
export function useNow(): number {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const id = window.setInterval(() => setNow(Date.now()), 60_000);
    return () => window.clearInterval(id);
  }, []);
  return now;
}

/** How a hold's time stands: waiting to be confirmed, no end, time left (warning colour when soon), or expired. */
export function HoldTimeChip({ hold, now }: { hold: CustomerHoldDto; now: number }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const time = holdTime(hold, now);
  const until = hold.holdExpiresAt ? t('sales.holds.time.until', { when: fmt.dateTime(hold.holdExpiresAt) }) : '';
  switch (time.kind) {
    case 'pending':
      return <Chip size="small" color="info" label={t('sales.holds.time.pending')} />;
    case 'noExpiry':
      return (
        <Tooltip title={hold.status === 'OnHold' ? t('sales.holds.time.noExpiryHint') : ''}>
          <Chip size="small" variant="outlined" label={t('sales.holds.time.noExpiry')} />
        </Tooltip>
      );
    case 'left':
      return (
        <Tooltip title={until}>
          <Chip
            size="small"
            color={time.soon ? 'warning' : 'default'}
            variant={time.soon ? 'filled' : 'outlined'}
            label={t('sales.holds.time.left', { time: durationText(t, time.ms) })}
          />
        </Tooltip>
      );
    case 'expired':
      return (
        <Tooltip title={until}>
          <Chip size="small" color="error" label={t('sales.holds.time.expired', { time: durationText(t, time.ms) })} />
        </Tooltip>
      );
    default:
      return null;
  }
}

export function HoldStatusChip({ hold }: { hold: CustomerHoldDto }) {
  const { t } = useTranslation();
  const color =
    hold.status === 'PendingHold'
      ? 'info'
      : hold.status === 'Contacted'
        ? 'primary'
        : hold.status === 'Fulfilled'
          ? 'success'
          : 'default';
  return <Chip size="small" color={color} variant="outlined" label={t(`sales.holds.status.${hold.status}`)} />;
}

/** "M10 #146 · NM · Foil" */
export function printingText(t: Translate, h: Pick<CustomerHoldDto, 'setCode' | 'collectorNumber' | 'condition' | 'isFoil'>): string {
  return [
    h.setCode ? (h.collectorNumber ? `${h.setCode.toUpperCase()} #${h.collectorNumber}` : h.setCode.toUpperCase()) : null,
    h.condition ? t(`common.conditions.${h.condition}`, { defaultValue: h.condition }) : null,
    h.isFoil ? t('common.labels.foil') : null,
  ]
    .filter(Boolean)
    .join(' · ');
}

/** "Binder A · Lane 2 · page 3, pocket 4" (the site in front when asked). */
export function whereText(
  t: Translate,
  h: Pick<CustomerHoldDto, 'locationName' | 'section' | 'page' | 'slot' | 'siteName'>,
  withSite = false,
): string {
  return [
    withSite ? h.siteName : null,
    h.locationName ?? t('sales.holds.noLocation'),
    h.section || null,
    h.page != null ? (h.slot != null ? t('sales.holds.pagePocket', { page: h.page, slot: h.slot }) : t('sales.holds.page', { page: h.page })) : null,
  ]
    .filter(Boolean)
    .join(' · ');
}

/** Every query that shows holds, buy lists or the copies they reserve. */
export function useRefreshHolds() {
  const qc = useQueryClient();
  return () => {
    for (const key of [
      'customer-holds',
      'customer-hold-count',
      'customer-buy-list',
      'customer-buy-list-overview',
      'customer-buy-list-stock',
      'customers',
      'collection',
      'location-cards',
      'orders',
    ])
      void qc.invalidateQueries({ queryKey: [key] });
  };
}

/** Runs one hold action and refreshes everything that shows holds. New holds it flagged (copies let go and handed
 *  to the next customer) reach `CustomerHoldAlert` on their own. */
export function useHoldAction(onDone?: (result: CustomerHoldActionResultDto) => void) {
  const refresh = useRefreshHolds();
  return useMutation({
    mutationFn: (run: () => Promise<CustomerHoldActionResultDto>) => run(),
    onSuccess: (result) => {
      refresh();
      onDone?.(result);
    },
  });
}
