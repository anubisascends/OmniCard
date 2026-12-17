import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Button,
  IconButton,
  InputAdornment,
  MenuItem,
  Stack,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import DeleteIcon from '@mui/icons-material/Delete';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { OrderDetailDto, PaymentTender } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { SelectField } from '../SelectField';
import { pointsFor } from '../../lib/rewardMath';
import { usePointsText, useRewardStatus } from '../rewards/useRewards';

const TENDERS: PaymentTender[] = ['Cash', 'Card', 'Check', 'StoreCredit', 'GiftCard', 'RewardPoints', 'Other'];
const cents = (n: number) => Math.round(n * 100) / 100;

/** What a manual order comes to: its lines (after any discount), tax and the shipping charged. */
export function orderTotal(detail: OrderDetailDto): number {
  const o = detail.order;
  const items = detail.lines.reduce((sum, l) => sum + l.unitSalePrice * l.quantity, 0);
  const discount = o.discountTotal ?? 0;
  return cents(items - discount + (o.pricesIncludeTax ? 0 : (o.taxTotal ?? 0)) + o.shippingChargedToBuyer);
}

/**
 * The order panel's payments (manual orders, OmniCard Server): what's been paid and how, what's still due, and
 * a row to record the next payment. Store credit, gift card and reward point payments spend from the customer's credit,
 * the card or their points; taking such a payment off (before the order ships) gives the money back.
 */
export function OrderPaymentsSection({
  orderId,
  detail,
  editable,
  canEdit,
  onChanged,
}: {
  orderId: number;
  detail: OrderDetailDto;
  /** The order hasn't shipped: payments can still be taken off. */
  editable: boolean;
  /** The user may change orders. */
  canEdit: boolean;
  onChanged: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  // Refunds (negative payments of a return) show under Returns. A refund comes off both the total and what was
  // paid, so what's due doesn't move.
  const all = detail.payments ?? [];
  const payments = all.filter((p) => p.returnId == null);
  const refunded = cents((detail.returns ?? []).reduce((sum, r) => sum + r.refundTotal, 0));
  const total = cents(orderTotal(detail) - refunded);
  const paid = cents(all.reduce((sum, p) => sum + p.amount, 0));
  const due = cents(total - paid);

  const [tender, setTender] = useState<PaymentTender>('Cash');
  const [amount, setAmount] = useState('');
  const [reference, setReference] = useState('');

  // The customer's reward points can pay while the order hasn't shipped.
  const pointsText = usePointsText();
  const program = useRewardStatus();
  const rewards = useQuery({
    queryKey: ['order-rewards', orderId, due],
    queryFn: () => api.orderRewards(orderId),
    enabled: editable && canEdit && due > 0 && program.allowRedemption,
  }).data;
  const pointsMax = rewards?.allowRedemption ? rewards.maxCredit : 0;

  const done = () => {
    onChanged();
    void qc.invalidateQueries({ queryKey: ['customers'] });
    void qc.invalidateQueries({ queryKey: ['customer-rewards'] });
    void qc.invalidateQueries({ queryKey: ['order-rewards', orderId] });
  };
  // Left empty, a payment takes all that's due (with points: all they can pay).
  const suggested = tender === 'RewardPoints' ? Math.min(due, pointsMax) : due;
  const amountValue = amount.trim() === '' ? suggested : Number(amount);
  const add = useMutation({
    mutationFn: () =>
      api.orderPaymentAdd(orderId, {
        tender,
        amount: amountValue,
        reference: reference.trim() || null,
      }),
    onSuccess: () => {
      setAmount('');
      setReference('');
      setTender('Cash');
      done();
    },
  });
  const remove = useMutation({
    mutationFn: (paymentId: number) => api.orderPaymentRemove(orderId, paymentId),
    onSuccess: done,
  });

  const canAdd =
    canEdit &&
    due > 0 &&
    Number.isFinite(amountValue) &&
    amountValue > 0 &&
    (tender !== 'GiftCard' || reference.trim().length >= 6) &&
    (tender !== 'RewardPoints' || amountValue <= pointsMax) &&
    !add.isPending;
  const referenceLabel =
    tender === 'GiftCard'
      ? t('counter.pay.giftCardNumber')
      : tender === 'Card'
        ? t('counter.pay.cardReference')
        : tender === 'Check'
          ? t('counter.pay.checkReference')
          : tender === 'Other'
            ? t('counter.pay.otherReference')
            : null;

  return (
    <Stack spacing={1}>
      <Typography variant="subtitle1">{t('sales.orderDetail.payments.title')}</Typography>
      {payments.length === 0 && (
        <Typography variant="body2" color="text.secondary">
          {t('sales.orderDetail.payments.none')}
        </Typography>
      )}
      {payments.map((p) => (
        <Stack key={p.id} direction="row" alignItems="center" spacing={1}>
          <Typography variant="body2" sx={{ flexGrow: 1 }}>
            {t(`counter.tenders.${p.tender}`)}
            {p.reference ? ` · ${p.reference}` : ''}
            <Typography variant="caption" color="text.secondary" component="span">
              {` · ${fmt.date(p.createdAt)} · ${p.createdByName}`}
            </Typography>
          </Typography>
          <Typography variant="body2">{fmt.money(p.amount)}</Typography>
          {editable && canEdit && (
            <Tooltip title={t('sales.orderDetail.payments.remove')}>
              <span>
                <IconButton
                  size="small"
                  disabled={remove.isPending}
                  aria-label={t('sales.orderDetail.payments.remove')}
                  onClick={() => {
                    if (confirm(t('sales.orderDetail.payments.removeConfirm'))) remove.mutate(p.id);
                  }}
                >
                  <DeleteIcon fontSize="small" />
                </IconButton>
              </span>
            </Tooltip>
          )}
        </Stack>
      ))}
      <Stack direction="row" justifyContent="space-between">
        <Typography variant="body2" fontWeight={600}>
          {due > 0
            ? t('sales.orderDetail.payments.due')
            : due < 0
              ? t('sales.orderDetail.payments.over')
              : t('sales.orderDetail.payments.paidInFull')}
        </Typography>
        <Typography variant="body2" fontWeight={600} color={due > 0 ? 'error.main' : due < 0 ? 'warning.main' : 'success.main'}>
          {due !== 0 ? fmt.money(Math.abs(due)) : ''}
        </Typography>
      </Stack>

      {canEdit && due > 0 && (
        <Stack direction="row" spacing={1} alignItems="flex-start" flexWrap="wrap" useFlexGap>
          <SelectField
            size="small"
            label={t('sales.orderDetail.payments.tender')}
            value={tender}
            onChange={(e) => {
              setTender(e.target.value as PaymentTender);
              setReference('');
            }}
            sx={{ minWidth: 175 }}
          >
            {TENDERS.filter((x) => x !== 'RewardPoints' || pointsMax > 0).map((x) => (
              <MenuItem key={x} value={x}>
                {t(`counter.tenders.${x}`)}
              </MenuItem>
            ))}
          </SelectField>
          <TextField
            size="small"
            type="number"
            label={t('counter.pay.amount')}
            value={amount}
            placeholder={String(suggested)}
            onChange={(e) => setAmount(e.target.value)}
            slotProps={{
              inputLabel: { shrink: true },
              htmlInput: { min: 0, step: 0.01 },
              input: { startAdornment: <InputAdornment position="start">$</InputAdornment> },
            }}
            sx={{ width: 130 }}
          />
          {referenceLabel && (
            <TextField
              size="small"
              label={referenceLabel}
              value={reference}
              required={tender === 'GiftCard'}
              onChange={(e) => setReference(e.target.value)}
              slotProps={{ htmlInput: { maxLength: tender === 'GiftCard' ? 40 : 100 } }}
              sx={{ flexGrow: 1, minWidth: 160 }}
            />
          )}
          <Button variant="outlined" disabled={!canAdd} onClick={() => add.mutate()}>
            {t('sales.orderDetail.payments.add')}
          </Button>
        </Stack>
      )}
      {tender === 'StoreCredit' && canEdit && due > 0 && (
        <Typography variant="caption" color="text.secondary">
          {t('sales.orderDetail.payments.creditHint')}
        </Typography>
      )}
      {tender === 'RewardPoints' && rewards && canEdit && due > 0 && (
        <Typography variant="caption" color="text.secondary">
          {amountValue > pointsMax
            ? t('rewards.pay.tooMuch', { amount: fmt.money(pointsMax) })
            : pointsText('pay.costs', pointsFor(amountValue, rewards.pointsPerDollar), { balance: fmt.number(rewards.balance) })}
        </Typography>
      )}
      {add.isError && <Alert severity="error">{(add.error as Error).message}</Alert>}
      {remove.isError && <Alert severity="error">{(remove.error as Error).message}</Alert>}
    </Stack>
  );
}
