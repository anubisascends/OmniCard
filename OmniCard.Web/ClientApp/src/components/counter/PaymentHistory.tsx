import { Fragment, type ReactNode } from 'react';
import { Box, Divider, Stack, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import type { OrderPaymentDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';

/**
 * Payments in the order they were taken: how, how much, when, by whom and with what reference. A voided one stays in
 * the list, struck through, with who voided it and when; money given back on its own is a row of its own.
 */
export function PaymentHistory({
  payments,
  action,
}: {
  payments: OrderPaymentDto[];
  /** What can be done with a payment, at the end of its row. */
  action?: (payment: OrderPaymentDto) => ReactNode;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  // A void shows on the payment it took back.
  const rows = payments.filter((p) => p.reversesPaymentId == null);
  return (
    <Stack spacing={0.75}>
      {rows.map((p, i) => {
        const voided = p.voidedAt != null;
        const strike = voided ? { textDecoration: 'line-through', color: 'text.disabled' } : undefined;
        return (
          <Fragment key={p.id}>
            {i > 0 && <Divider />}
            <Stack direction="row" spacing={1} alignItems="center">
              <Box sx={{ flexGrow: 1, minWidth: 0 }}>
                <Typography variant="body2" sx={{ overflowWrap: 'anywhere', ...strike }}>
                  {p.amount < 0
                    ? t('counter.tab.givenBack', { tender: t(`counter.tenders.${p.tender}`) })
                    : t(`counter.tenders.${p.tender}`)}
                  {p.reference ? ` · ${p.reference}` : ''}
                </Typography>
                <Typography variant="caption" color="text.secondary" component="div">
                  {[fmt.dateTime(p.createdAt), p.createdByName].filter(Boolean).join(' · ')}
                  {p.tendered != null &&
                    p.tendered > p.amount &&
                    ` ${t('sales.orderDetail.tenderedChange', { tendered: fmt.money(p.tendered), change: fmt.money(p.tendered - p.amount) })}`}
                </Typography>
                {voided && (
                  <Typography variant="caption" color="error" component="div">
                    {t('counter.tab.voidedBy', { when: fmt.dateTime(p.voidedAt!), name: p.voidedByName || '—' })}
                  </Typography>
                )}
              </Box>
              <Typography
                variant="body2"
                fontWeight={600}
                color={p.amount < 0 ? 'error' : undefined}
                sx={{ whiteSpace: 'nowrap', ...strike }}
              >
                {fmt.money(p.amount)}
              </Typography>
              {action?.(p)}
            </Stack>
          </Fragment>
        );
      })}
    </Stack>
  );
}
