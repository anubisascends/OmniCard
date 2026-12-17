import { useEffect, useState, type ReactNode } from 'react';
import {
  Alert,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  IconButton,
  InputAdornment,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import CloseIcon from '@mui/icons-material/Close';
import { useTranslation } from 'react-i18next';
import { api, ApiError } from '../../api/client';
import type { CounterPaymentRequest, PaymentTender, RewardPreviewDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { pointsFor } from '../../lib/rewardMath';
import { usePointsText } from '../rewards/useRewards';

const TENDERS: PaymentTender[] = ['Cash', 'Card', 'Check', 'StoreCredit', 'GiftCard', 'RewardPoints', 'Other'];

interface PaymentRow {
  key: number;
  tender: PaymentTender;
  amount: string;
  reference: string;
  /** Gift card: the balance found for the typed number. */
  balance?: number | null;
  balanceError?: string | null;
}

const cents = (n: number) => Math.round(n * 100) / 100;
const amountOf = (row: PaymentRow) => {
  const n = Number(row.amount);
  return Number.isFinite(n) && n > 0 ? cents(n) : 0;
};

/**
 * Take payment at the counter (a cart, a pre-order pickup): one or more tenders (split payments), cash may be more
 * than what's due (the rest is change). The caller sends the amount it showed as the expected total, so a price that
 * changed meanwhile is refused instead of charged.
 */
export function PayDialog({
  amount,
  walkIn,
  customerCredit,
  points,
  open,
  title,
  summary,
  onClose,
  onSubmit,
  onStale,
}: {
  /** What's due now. */
  amount: number;
  walkIn: boolean;
  customerCredit?: number | null;
  /** The customer's reward points, when they can be taken here as a payment (a pickup). On a counter sale points are
   * on the cart instead, and `amount` is what's left. */
  points?: RewardPreviewDto | null;
  open: boolean;
  title?: string;
  /** Shown above the amount (what's being paid for). */
  summary?: ReactNode;
  onClose: () => void;
  /** Sends the payments; throws on failure (the message is shown). */
  onSubmit: (payments: CounterPaymentRequest[]) => Promise<void>;
  /** The sale moved on the server (a price or copy changed): reload it. */
  onStale?: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const pointsText = usePointsText();
  const [rows, setRows] = useState<PaymentRow[]>([]);
  const [nextKey, setNextKey] = useState(1);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (open) {
      setRows([]);
      setError(null);
    }
  }, [open]);

  const total = amount;
  const paid = cents(rows.reduce((s, r) => s + amountOf(r), 0));
  const cashPaid = cents(rows.filter((r) => r.tender === 'Cash').reduce((s, r) => s + amountOf(r), 0));
  const otherPaid = cents(paid - cashPaid);
  const remaining = cents(Math.max(0, total - paid));
  const change = cents(Math.max(0, paid - total));
  const credit = walkIn ? 0 : (customerCredit ?? 0);

  const problems: string[] = [];
  if (otherPaid > total) problems.push(t('counter.pay.onlyCashOver'));
  if (rows.some((r) => r.tender === 'GiftCard' && r.reference.trim().length < 6)) problems.push(t('counter.pay.giftCardNumberNeeded'));
  if (rows.some((r) => r.tender === 'GiftCard' && r.balance != null && amountOf(r) > r.balance))
    problems.push(t('counter.pay.giftCardShort'));
  const creditUsed = cents(rows.filter((r) => r.tender === 'StoreCredit').reduce((s, r) => s + amountOf(r), 0));
  if (creditUsed > credit) problems.push(t('counter.pay.creditShort', { amount: fmt.money(credit) }));
  const pointsMax = points?.allowRedemption ? points.maxCredit : 0;
  const pointsUsed = cents(rows.filter((r) => r.tender === 'RewardPoints').reduce((s, r) => s + amountOf(r), 0));
  const pointsCost = points ? pointsFor(pointsUsed, points.pointsPerDollar) : 0;
  if (pointsUsed > pointsMax) problems.push(t('rewards.pay.tooMuch', { amount: fmt.money(pointsMax) }));
  else if (points && pointsUsed > 0 && pointsCost < points.minimumPoints)
    problems.push(pointsText('pay.tooFew', points.minimumPoints, { amount: fmt.money(points.minimumPoints / points.pointsPerDollar) }));
  const canComplete = !busy && remaining === 0 && problems.length === 0 && (total === 0 || rows.some((r) => amountOf(r) > 0));

  const add = (tender: PaymentTender) => {
    let amount = remaining;
    if (tender === 'StoreCredit') amount = Math.min(remaining, cents(credit - creditUsed));
    if (tender === 'RewardPoints') amount = Math.min(remaining, cents(pointsMax - pointsUsed));
    setRows((rs) => [...rs, { key: nextKey, tender, amount: amount > 0 ? String(amount) : '', reference: '' }]);
    setNextKey((k) => k + 1);
  };
  const update = (key: number, patch: Partial<PaymentRow>) =>
    setRows((rs) => rs.map((r) => (r.key === key ? { ...r, ...patch } : r)));
  const remove = (key: number) => setRows((rs) => rs.filter((r) => r.key !== key));

  const checkGiftCard = async (row: PaymentRow) => {
    const code = row.reference.trim();
    if (code.length < 6) return;
    try {
      const card = await api.giftCard(code);
      if (card.disabled) {
        update(row.key, { balance: null, balanceError: t('counter.pay.giftCardDisabled') });
        return;
      }
      // Use what the card holds when it's less than this row asks for.
      const want = amountOf(row);
      update(row.key, {
        balance: card.balance,
        balanceError: null,
        amount: want > card.balance ? String(card.balance) : row.amount,
      });
    } catch (e) {
      update(row.key, { balance: null, balanceError: (e as Error).message });
    }
  };

  /** Quick cash amounts: exact, and the next round notes up from what's left. */
  const cashQuick = (() => {
    const due = cents(total - otherPaid);
    if (due <= 0) return [] as number[];
    const ups = [1, 5, 10, 20, 50, 100].map((step) => Math.ceil(due / step) * step).filter((v) => v > due);
    return [due, ...Array.from(new Set(ups))].slice(0, 5);
  })();
  const setCash = (amount: number) => {
    const cashRows = rows.filter((r) => r.tender === 'Cash');
    if (cashRows.length === 0) {
      setRows((rs) => [...rs, { key: nextKey, tender: 'Cash', amount: String(amount), reference: '' }]);
      setNextKey((k) => k + 1);
    } else {
      // One cash row takes the whole cash amount; any others are cleared.
      setRows((rs) =>
        rs
          .filter((r) => r.tender !== 'Cash' || r.key === cashRows[0].key)
          .map((r) => (r.key === cashRows[0].key ? { ...r, amount: String(amount) } : r)),
      );
    }
  };

  const complete = async () => {
    if (!canComplete) return;
    setBusy(true);
    setError(null);
    try {
      await onSubmit(
        rows
          .filter((r) => amountOf(r) > 0)
          .map((r) => ({ tender: r.tender, amount: amountOf(r), reference: r.reference.trim() || null })),
      );
    } catch (e) {
      setError((e as Error).message);
      if (e instanceof ApiError && e.status === 409) onStale?.();
    } finally {
      setBusy(false);
    }
  };

  const referenceLabel = (tender: PaymentTender) =>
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
    <Dialog open={open} onClose={busy ? undefined : onClose} fullWidth maxWidth="sm">
      <DialogTitle>{title ?? t('counter.pay.title')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          {summary}
          <Typography variant="h4" textAlign="center">
            {fmt.money(total)}
          </Typography>
          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap justifyContent="center">
            {TENDERS.filter((tender) => tender !== 'RewardPoints' || pointsMax > 0).map((tender) => (
              <Button
                key={tender}
                variant="outlined"
                disabled={
                  busy ||
                  (tender === 'StoreCredit' && (credit <= 0 || creditUsed >= credit)) ||
                  (tender === 'RewardPoints' && rows.some((r) => r.tender === 'RewardPoints'))
                }
                onClick={() => add(tender)}
              >
                {tender === 'StoreCredit' && credit > 0
                  ? t('counter.pay.storeCreditWithBalance', { amount: fmt.money(credit) })
                  : tender === 'RewardPoints'
                    ? t('rewards.pay.tender', { amount: fmt.money(pointsMax) })
                    : t(`counter.tenders.${tender}`)}
              </Button>
            ))}
          </Stack>
          {walkIn && (
            <Typography variant="caption" color="text.secondary" textAlign="center">
              {t('counter.pay.walkInNoCredit')}
            </Typography>
          )}

          {rows.map((row) => {
            const refLabel = referenceLabel(row.tender);
            return (
              <Box key={row.key}>
                <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} alignItems={{ sm: 'center' }}>
                  <Typography sx={{ width: 110, flexShrink: 0 }}>{t(`counter.tenders.${row.tender}`)}</Typography>
                  <TextField
                    size="small"
                    type="number"
                    autoFocus
                    label={row.tender === 'Cash' ? t('counter.pay.cashHanded') : t('counter.pay.amount')}
                    value={row.amount}
                    onChange={(e) => update(row.key, { amount: e.target.value })}
                    onKeyDown={(e) => {
                      if (e.key === 'Enter') {
                        e.preventDefault();
                        void complete();
                      }
                    }}
                    slotProps={{
                      htmlInput: { min: 0, step: 0.01 },
                      input: { startAdornment: <InputAdornment position="start">$</InputAdornment> },
                    }}
                    sx={{ width: 150 }}
                  />
                  {refLabel && (
                    <TextField
                      size="small"
                      fullWidth
                      label={refLabel}
                      value={row.reference}
                      required={row.tender === 'GiftCard'}
                      onChange={(e) => update(row.key, { reference: e.target.value, balance: undefined, balanceError: null })}
                      onBlur={() => row.tender === 'GiftCard' && void checkGiftCard(row)}
                      onKeyDown={(e) => {
                        if (e.key === 'Enter' && row.tender === 'GiftCard') {
                          e.preventDefault();
                          void checkGiftCard(row);
                        }
                      }}
                      slotProps={{ htmlInput: { maxLength: row.tender === 'GiftCard' ? 40 : 100 } }}
                    />
                  )}
                  <IconButton size="small" onClick={() => remove(row.key)} aria-label={t('common.actions.remove')}>
                    <CloseIcon fontSize="small" />
                  </IconButton>
                </Stack>
                {row.tender === 'RewardPoints' && points && pointsCost > 0 && (
                  <Typography variant="caption" color="text.secondary" sx={{ ml: { sm: '118px' } }}>
                    {pointsText('pay.costs', pointsCost, { balance: fmt.number(points.balance) })}
                  </Typography>
                )}
                {row.tender === 'GiftCard' && row.balance != null && (
                  <Typography variant="caption" color="text.secondary" sx={{ ml: { sm: '118px' } }}>
                    {t('counter.pay.giftCardBalance', { amount: fmt.money(row.balance) })}
                  </Typography>
                )}
                {row.tender === 'GiftCard' && row.balanceError && (
                  <Typography variant="caption" color="error" sx={{ ml: { sm: '118px' } }}>
                    {row.balanceError}
                  </Typography>
                )}
              </Box>
            );
          })}

          {cashQuick.length > 0 && (
            <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap alignItems="center">
              <Typography variant="body2" color="text.secondary">
                {t('counter.pay.quickCash')}
              </Typography>
              {cashQuick.map((v, i) => (
                <Button key={v} size="small" variant={i === 0 ? 'contained' : 'outlined'} onClick={() => setCash(v)}>
                  {i === 0 ? t('counter.pay.exact', { amount: fmt.money(v) }) : fmt.money(v)}
                </Button>
              ))}
            </Stack>
          )}

          <Divider />
          <Stack direction="row" justifyContent="space-between">
            <Typography>{t('counter.pay.paid')}</Typography>
            <Typography>{fmt.money(paid)}</Typography>
          </Stack>
          {remaining > 0 ? (
            <Stack direction="row" justifyContent="space-between">
              <Typography color="error" fontWeight={600}>
                {t('counter.pay.remaining')}
              </Typography>
              <Typography color="error" fontWeight={600}>
                {fmt.money(remaining)}
              </Typography>
            </Stack>
          ) : (
            <Stack direction="row" justifyContent="space-between">
              <Typography color="success.main" variant="h6">
                {t('counter.pay.changeDue')}
              </Typography>
              <Typography color="success.main" variant="h6">
                {fmt.money(change)}
              </Typography>
            </Stack>
          )}
          {problems.map((p) => (
            <Alert key={p} severity="warning">
              {p}
            </Alert>
          ))}
          {error && <Alert severity="error">{error}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={busy}>
          {t('common.actions.cancel')}
        </Button>
        <Button variant="contained" size="large" disabled={!canComplete} onClick={() => void complete()}>
          {busy ? t('counter.pay.completing') : t('counter.pay.complete')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
