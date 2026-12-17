import { useEffect, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, CircularProgress, Dialog, DialogContent, Divider, MenuItem, Stack, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { PaymentTender, PreOrderPickUpResultDto } from '../../api/types';
import { useCanOrAsk, useManagerApproval } from '../staff/ManagerApproval';
import { useFormatters } from '../../i18n/format';
import { SelectField } from '../SelectField';
import { PayDialog } from '../counter/PayDialog';

const GIVE_BACK_TENDERS: PaymentTender[] = ['Cash', 'Card', 'Check', 'StoreCredit', 'Other'];

/**
 * Pick up a pre-order at the counter: what's set aside (and where), its total with tax, what was paid already, and
 * the rest taken like a counter sale. Copies still waiting move on to a new pre-order; money paid beyond this pickup
 * moves with them, or is given back when nothing is left waiting.
 */
export function PickUpDialog({
  preOrderId,
  onClose,
  onDone,
}: {
  preOrderId: number | null;
  onClose: () => void;
  onDone: (result: PreOrderPickUpResultDto) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { canOrAsk } = useCanOrAsk();
  const withApproval = useManagerApproval();
  const [giveBack, setGiveBack] = useState<PaymentTender>('Cash');
  const open = preOrderId != null;
  const query = useQuery({
    queryKey: ['preorder', preOrderId],
    queryFn: () => api.preOrder(preOrderId!),
    enabled: open,
  });
  useEffect(() => {
    if (open) setGiveBack('Cash');
  }, [open]);

  const order = query.data;
  const pickUp = order?.pickUp;
  if (!open) return null;
  if (!order || !pickUp) {
    return (
      <Dialog open onClose={onClose} fullWidth maxWidth="xs">
        <DialogContent>
          {query.isLoading ? (
            <CircularProgress />
          ) : (
            <Alert severity="warning">{query.error ? (query.error as Error).message : t('preorders.counter.empty')}</Alert>
          )}
        </DialogContent>
      </Dialog>
    );
  }

  const waiting = order.items.reduce((s, i) => s + i.waiting, 0);
  const cannotGiveBack = pickUp.givesBack > 0 && !canOrAsk('sales.counter.refund');
  const summary = (
    <Stack spacing={1}>
      <Typography fontWeight={600}>
        {order.customerName}
        {order.customerPhone ? ` · ${order.customerPhone}` : ''}
      </Typography>
      <Typography variant="body2" color="text.secondary">
        {t('preorders.pickUp.here')}
      </Typography>
      {order.items
        .filter((i) => i.setAside > 0)
        .map((i) => (
          <Stack key={i.productId} direction="row" justifyContent="space-between" spacing={1}>
            <Typography variant="body2">
              {i.name} ×{fmt.number(i.setAside)}
              <Typography component="span" variant="caption" color="text.secondary">
                {' · '}
                {i.places.map((p) => [p.locationName ?? t('preorders.drawer.noPlace'), p.section].filter(Boolean).join(' ▸ ')).join(', ')}
              </Typography>
            </Typography>
            <Typography variant="body2">{fmt.money(i.setAside * i.unitPrice)}</Typography>
          </Stack>
        ))}
      <Divider />
      <Row label={t('preorders.drawer.subtotal')} value={fmt.money(pickUp.subtotal)} />
      <Row label={t('preorders.drawer.tax', { label: order.taxLabel })} value={fmt.money(pickUp.tax)} />
      <Row label={t('preorders.pickUp.total', { label: order.taxLabel })} value={fmt.money(pickUp.total)} strong />
      <Row label={t('preorders.pickUp.paidAlready')} value={fmt.money(order.paid)} />
      {pickUp.partial && (
        <Alert severity="info">
          {t('preorders.pickUp.partial', { count: waiting })}
          {pickUp.movesOn > 0 && ` ${t('preorders.pickUp.movesOn', { amount: fmt.money(pickUp.movesOn) })}`}
        </Alert>
      )}
      {pickUp.givesBack > 0 && (
        <Stack spacing={1}>
          <Alert severity={cannotGiveBack ? 'error' : 'warning'}>
            {cannotGiveBack
              ? t('preorders.pickUp.noRefundRight')
              : t('preorders.pickUp.givesBack', { amount: fmt.money(pickUp.givesBack) })}
          </Alert>
          {!cannotGiveBack && (
            <SelectField size="small" value={giveBack} onChange={(e) => setGiveBack(e.target.value as PaymentTender)}>
              {GIVE_BACK_TENDERS.map((tender) => (
                <MenuItem key={tender} value={tender}>
                  {t(`counter.tenders.${tender}`)}
                </MenuItem>
              ))}
            </SelectField>
          )}
        </Stack>
      )}
      <Divider />
    </Stack>
  );

  return (
    <PayDialog
      open
      amount={pickUp.due}
      walkIn={false}
      customerCredit={order.customerCredit}
      points={order.rewards}
      title={t('preorders.pickUp.title', { id: order.id })}
      summary={summary}
      onClose={onClose}
      onStale={() => void qc.invalidateQueries({ queryKey: ['preorder', order.id] })}
      onSubmit={async (payments) => {
        if (cannotGiveBack) throw new Error(t('preorders.pickUp.noRefundRight'));
        const result = await withApproval(() => api.preOrderPickUp(order.id, pickUp.total, payments, giveBack));
        void qc.invalidateQueries({ queryKey: ['preorders'] });
        void qc.invalidateQueries({ queryKey: ['preorder'] });
        void qc.invalidateQueries({ queryKey: ['counter-stock'] });
        void qc.invalidateQueries({ queryKey: ['orders'] });
        void qc.invalidateQueries({ queryKey: ['register-shift'] });
        void qc.invalidateQueries({ queryKey: ['customers'] });
        void qc.invalidateQueries({ queryKey: ['customer-rewards'] });
        onDone(result);
      }}
    />
  );
}

function Row({ label, value, strong }: { label: string; value: string; strong?: boolean }) {
  return (
    <Stack direction="row" justifyContent="space-between">
      <Typography variant="body2" fontWeight={strong ? 600 : undefined}>
        {label}
      </Typography>
      <Typography variant="body2" fontWeight={strong ? 600 : undefined}>
        {value}
      </Typography>
    </Stack>
  );
}
