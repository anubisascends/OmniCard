import { useEffect, useState, type ReactNode } from 'react';
import {
  Alert,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import { useTranslation } from 'react-i18next';
import type { CounterCartDto, PaymentTender } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { paymentsLeft } from '../../lib/tickets';
import { touchSx } from '../register/TouchKeypad';

const big = { minHeight: 48, ...touchSx };

/** A dialog that gives money back: says what will happen, sends it, and shows why when the server refused. */
function GiveBackShell({
  open,
  title,
  children,
  confirmLabel,
  onClose,
  onConfirm,
}: {
  open: boolean;
  title: string;
  children: ReactNode;
  confirmLabel: string;
  onClose: () => void;
  onConfirm: () => Promise<void>;
}) {
  const { t } = useTranslation();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    if (open) setError(null);
  }, [open]);
  const confirm = async () => {
    setBusy(true);
    setError(null);
    try {
      await onConfirm();
      onClose();
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };
  return (
    <Dialog open={open} onClose={busy ? undefined : onClose} fullWidth maxWidth="xs">
      <DialogTitle>{title}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 0.5 }}>
          {children}
          {error && <Alert severity="error">{error}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2, gap: 2, justifyContent: 'space-between' }}>
        <Button onClick={onClose} disabled={busy} sx={big}>
          {t('common.actions.cancel')}
        </Button>
        <Button variant="contained" color="error" disabled={busy} onClick={() => void confirm()} sx={big}>
          {confirmLabel}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

function ReasonField({ value, onChange }: { value: string; onChange: (value: string) => void }) {
  const { t } = useTranslation();
  return (
    <TextField
      label={t('counter.tab.reason')}
      value={value}
      onChange={(e) => onChange(e.target.value)}
      slotProps={{ htmlInput: { maxLength: 200 } }}
    />
  );
}

function AmountRow({ label, amount, bold }: { label: string; amount: string; bold?: boolean }) {
  return (
    <Stack direction="row" justifyContent="space-between" spacing={2}>
      <Typography variant="body2" fontWeight={bold ? 600 : undefined}>
        {label}
      </Typography>
      <Typography variant="body2" fontWeight={bold ? 600 : undefined}>
        {amount}
      </Typography>
    </Stack>
  );
}

/** Voids a ticket that was partly paid, after showing every payment that goes back. */
export function VoidTicketDialog({
  open,
  cart,
  onClose,
  onVoid,
}: {
  open: boolean;
  cart: CounterCartDto;
  onClose: () => void;
  onVoid: (reason: string | null) => Promise<void>;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [reason, setReason] = useState('');
  useEffect(() => {
    if (open) setReason('');
  }, [open]);
  const left = paymentsLeft(cart.payments);
  return (
    <GiveBackShell
      open={open}
      title={t('counter.tab.voidTicketTitle', { id: cart.id })}
      confirmLabel={t('counter.tab.voidTicketConfirm', { amount: fmt.money(cart.paid) })}
      onClose={onClose}
      onConfirm={() => onVoid(reason.trim() || null)}
    >
      <Typography>{t('counter.tab.voidTicketHint', { amount: fmt.money(cart.paid) })}</Typography>
      <Stack spacing={0.5}>
        {cart.payments
          .filter((p) => (left.get(p.id) ?? 0) > 0)
          .map((p) => (
            <AmountRow
              key={p.id}
              label={[t(`counter.tenders.${p.tender}`), p.reference, fmt.date(p.createdAt)].filter(Boolean).join(' · ')}
              amount={fmt.money(left.get(p.id)!)}
            />
          ))}
        <AmountRow label={t('counter.tab.goesBack')} amount={fmt.money(cart.paid)} bold />
      </Stack>
      <ReasonField value={reason} onChange={setReason} />
    </GiveBackShell>
  );
}

/** Voids one payment on an open ticket. */
export function VoidPaymentDialog({
  cart,
  paymentId,
  onClose,
  onVoid,
}: {
  cart: CounterCartDto;
  paymentId: number | null;
  onClose: () => void;
  onVoid: (paymentId: number, reason: string | null) => Promise<void>;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [reason, setReason] = useState('');
  // Keeps its words while the dialog fades out (what's left of the payment is nothing by then).
  const [shown, setShown] = useState<{ tender: PaymentTender; amount: number } | null>(null);
  useEffect(() => {
    const payment = cart.payments.find((p) => p.id === paymentId);
    if (!payment) return;
    setShown({ tender: payment.tender, amount: paymentsLeft(cart.payments).get(payment.id) ?? payment.amount });
    setReason('');
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [paymentId]);
  return (
    <GiveBackShell
      open={paymentId != null}
      title={t('counter.tab.voidPaymentTitle')}
      confirmLabel={t('counter.tab.voidPayment')}
      onClose={onClose}
      onConfirm={() => onVoid(paymentId!, reason.trim() || null)}
    >
      {shown && (
        <Typography>
          {t(shown.tender === 'Cash' ? 'counter.tab.voidCashHint' : 'counter.tab.voidPaymentHint', {
            amount: fmt.money(shown.amount),
            tender: t(`counter.tenders.${shown.tender}`),
          })}
        </Typography>
      )}
      <ReasonField value={reason} onChange={setReason} />
    </GiveBackShell>
  );
}

const BACK_TENDERS: PaymentTender[] = ['Cash', 'Card', 'Check', 'StoreCredit', 'Other'];

/** Gives back what was paid beyond the total (items were taken off since): money the way the cashier picks, the part
 * points paid as points. */
export function RefundExcessDialog({
  open,
  cart,
  onClose,
  onRefund,
}: {
  open: boolean;
  cart: CounterCartDto;
  onClose: () => void;
  onRefund: (tender: PaymentTender, reference: string | null) => Promise<void>;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [tender, setTender] = useState<PaymentTender>('Cash');
  const [reference, setReference] = useState('');
  const tenders = BACK_TENDERS.filter((x) => x !== 'StoreCredit' || !cart.walkIn);
  useEffect(() => {
    if (!open) return;
    // Back the way the last of it came, where that's possible.
    const last = [...cart.payments].reverse().find((p) => p.amount > 0 && p.voidedAt == null && tenders.includes(p.tender));
    setTender(last?.tender ?? 'Cash');
    setReference('');
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);
  const money = Math.max(0, Math.round((cart.overpaid - cart.overpaidPoints) * 100) / 100);
  return (
    <GiveBackShell
      open={open}
      title={t('counter.tab.giveBackTitle')}
      confirmLabel={t('counter.tab.giveBackAmount', { amount: fmt.money(cart.overpaid) })}
      onClose={onClose}
      onConfirm={() => onRefund(tender, reference.trim() || null)}
    >
      {cart.overpaidPoints > 0 && (
        <Typography>{t('counter.tab.pointsGoBack', { amount: fmt.money(cart.overpaidPoints) })}</Typography>
      )}
      {money > 0 && (
        <>
          <Typography>{t('counter.tab.giveBackHow', { amount: fmt.money(money) })}</Typography>
          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
            {tenders.map((x) => (
              <Button
                key={x}
                variant={x === tender ? 'contained' : 'outlined'}
                aria-pressed={x === tender}
                onClick={() => setTender(x)}
                sx={{ ...big, flex: '1 1 30%' }}
              >
                {t(`counter.tenders.${x}`)}
              </Button>
            ))}
          </Stack>
          {tender !== 'Cash' && tender !== 'StoreCredit' && (
            <TextField
              label={
                tender === 'Card'
                  ? t('counter.pay.cardReference')
                  : tender === 'Check'
                    ? t('counter.pay.checkReference')
                    : t('counter.pay.otherReference')
              }
              value={reference}
              onChange={(e) => setReference(e.target.value)}
              slotProps={{ htmlInput: { maxLength: 100 } }}
            />
          )}
        </>
      )}
    </GiveBackShell>
  );
}
