import { useEffect, useRef, useState } from 'react';
import { Alert, Button, Chip, Paper, Stack, TextField, Typography } from '@mui/material';
import PaymentsIcon from '@mui/icons-material/Payments';
import PauseCircleOutlineIcon from '@mui/icons-material/PauseCircleOutline';
import PriceCheckIcon from '@mui/icons-material/PriceCheck';
import ReceiptLongIcon from '@mui/icons-material/ReceiptLong';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { CounterCartDto, PaymentTender } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { cartDue, paymentsLeft } from '../../lib/tickets';
import { touchSx } from '../register/TouchKeypad';
import { useCanOrAsk } from '../staff/ManagerApproval';
import { PartialPaymentDialog } from './PartialPaymentDialog';
import { PaymentHistory } from './PaymentHistory';
import { RefundExcessDialog, VoidPaymentDialog } from './TabDialogs';
import type { CounterSale } from './useCounterSale';

const big = { minHeight: 48, ...touchSx };

/** Opens the ticket's slip (items, payments so far, what's left), ready to print. */
function PrintTabButton({ id, inherit }: { id: number; inherit?: boolean }) {
  const { t } = useTranslation();
  return (
    <Button
      color={inherit ? 'inherit' : 'primary'}
      startIcon={<ReceiptLongIcon />}
      component="a"
      href={api.counterTabUrl(id)}
      target="_blank"
      rel="noopener"
      sx={big}
    >
      {t('counter.tab.print')}
    </Button>
  );
}

/** The ticket's name, which finds it again among the parked ones. Saved on leaving the box. */
export function TicketNameField({ sale, cart }: { sale: CounterSale; cart: CounterCartDto }) {
  const { t } = useTranslation();
  return (
    <TextField
      size="small"
      label={t('counter.cart.note')}
      helperText={t('counter.cart.noteHint')}
      defaultValue={cart.note ?? ''}
      key={`note-${cart.id}`}
      onBlur={(e) => {
        if ((e.target.value.trim() || null) !== (cart.note ?? null)) sale.setNote(e.target.value);
      }}
      onKeyDown={(e) => {
        if (e.key === 'Enter') (e.target as HTMLElement).blur();
      }}
      slotProps={{ htmlInput: { maxLength: 200 } }}
    />
  );
}

/** What was paid on the ticket so far: every payment, a way to void one, and giving back what's over the total. */
export function TicketPayments({ sale, cart }: { sale: CounterSale; cart: CounterCartDto }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { canOrAsk } = useCanOrAsk();
  const canRefund = canOrAsk('sales.counter.refund');
  const [voiding, setVoiding] = useState<number | null>(null);
  const [refunding, setRefunding] = useState(false);
  if (cart.payments.length === 0) return null;
  const left = paymentsLeft(cart.payments);
  return (
    <Paper variant="outlined" sx={{ p: 1.5 }}>
      <Stack spacing={1}>
        <Stack direction="row" alignItems="center" justifyContent="space-between" flexWrap="wrap" useFlexGap>
          <Stack direction="row" alignItems="center" spacing={1}>
            <Typography variant="subtitle2">{t('counter.tab.history')}</Typography>
            {cart.paymentStatus !== 'Unpaid' && cart.overpaid === 0 && (
              <Chip
                size="small"
                color={cart.paymentStatus === 'Paid' ? 'success' : 'warning'}
                label={t(`counter.tab.status.${cart.paymentStatus}`)}
              />
            )}
          </Stack>
          <PrintTabButton id={cart.id} />
        </Stack>
        {cart.overpaid > 0 && (
          <Alert
            severity="warning"
            action={
              canRefund ? (
                <Button color="inherit" disabled={sale.busy} onClick={() => setRefunding(true)} sx={big}>
                  {t('counter.tab.giveBack')}
                </Button>
              ) : undefined
            }
          >
            {t('counter.tab.overpaid', { amount: fmt.money(cart.overpaid) })}
          </Alert>
        )}
        <PaymentHistory
          payments={cart.payments}
          action={
            canRefund
              ? (p) =>
                  (left.get(p.id) ?? 0) > 0 && (
                    <Button color="error" disabled={sale.busy} onClick={() => setVoiding(p.id)} sx={big}>
                      {t('counter.tab.void')}
                    </Button>
                  )
              : undefined
          }
        />
      </Stack>
      <VoidPaymentDialog cart={cart} paymentId={voiding} onClose={() => setVoiding(null)} onVoid={sale.voidPayment} />
      <RefundExcessDialog open={refunding} cart={cart} onClose={() => setRefunding(false)} onRefund={sale.refundExcess} />
    </Paper>
  );
}

/**
 * The customer's store credit, by the Pay button: one tap puts all of it (or what's left to pay) on the ticket, the
 * other opens the keypad for part of it. Nothing for the walk-in customer, who has none.
 */
function TicketStoreCredit({ sale, cart, disabled, onPart }: { sale: CounterSale; cart: CounterCartDto; disabled: boolean; onPart: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [applying, setApplying] = useState(false);
  if (cart.walkIn) return null;
  const credit = cart.customerCredit ?? 0;
  const most = Math.min(credit, cartDue(cart));
  const apply = async () => {
    setApplying(true);
    try {
      await sale.addPayment({ tender: 'StoreCredit', amount: most, tendered: null, reference: null });
    } catch (e) {
      sale.setError((e as Error).message);
    } finally {
      setApplying(false);
    }
  };
  return (
    <Paper variant="outlined" component="section" aria-label={t('counter.credit.available')} sx={{ p: 1.5 }}>
      <Stack spacing={1}>
        <Stack direction="row" justifyContent="space-between" alignItems="baseline">
          <Typography variant="subtitle2">{t('counter.credit.available')}</Typography>
          <Typography fontWeight={600} color={credit > 0 ? 'success.main' : 'text.secondary'}>
            {fmt.money(credit)}
          </Typography>
        </Stack>
        {most > 0 && (
          <Stack direction="row" spacing={1}>
            <Button variant="contained" color="success" disabled={disabled || applying} onClick={() => void apply()} sx={{ ...big, flex: 1 }}>
              {t('counter.credit.apply', { amount: fmt.money(most) })}
            </Button>
            <Button variant="outlined" color="success" disabled={disabled || applying} onClick={onPart} sx={big}>
              {t('counter.credit.part')}
            </Button>
          </Stack>
        )}
      </Stack>
    </Paper>
  );
}

/**
 * The ticket's way forward: the big Pay button (Complete sale once nothing is due), and beside each other a partial
 * payment and putting the ticket back with the parked ones. A ticket paid too much goes nowhere before the rest is
 * given back, or more goes on it.
 */
export function TicketActions({
  sale,
  cart,
  huge,
  onPay,
}: {
  sale: CounterSale;
  cart: CounterCartDto;
  /** The register's size. */
  huge?: boolean;
  onPay: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [partial, setPartial] = useState<PaymentTender | null>(null);
  const [finishing, setFinishing] = useState(false);
  const due = cartDue(cart);
  const settled = due === 0 && cart.paid > 0;
  const stuck = sale.busy || finishing || cart.lines.length === 0 || cart.overpaid > 0;
  const second = { ...big, minHeight: huge ? 56 : 48, flex: 1 };
  const finish = async () => {
    setFinishing(true);
    try {
      await sale.complete([]);
    } catch (e) {
      sale.setError((e as Error).message);
    } finally {
      setFinishing(false);
    }
  };
  return (
    <Stack spacing={1.5}>
      <TicketStoreCredit sale={sale} cart={cart} disabled={stuck} onPart={() => setPartial('StoreCredit')} />
      <Button
        variant="contained"
        size="large"
        startIcon={<PaymentsIcon />}
        disabled={stuck}
        onClick={settled ? () => void finish() : onPay}
        sx={huge ? { minHeight: 80, fontSize: '1.5rem', fontWeight: 700, ...touchSx } : big}
      >
        {settled ? t('counter.pay.complete') : t('counter.pay.button', { amount: fmt.money(due) })}
      </Button>
      <Stack direction="row" spacing={1}>
        <Button
          variant="outlined"
          startIcon={<PriceCheckIcon />}
          disabled={stuck || cart.balanceDue <= 0}
          onClick={() => setPartial('Cash')}
          sx={second}
        >
          {t('counter.tab.partial')}
        </Button>
        <Button
          variant={cart.paid > 0 && !settled ? 'contained' : 'outlined'}
          color="secondary"
          startIcon={<PauseCircleOutlineIcon />}
          disabled={stuck}
          onClick={() => sale.newSale()}
          sx={second}
        >
          {cart.parkedAt || cart.paid > 0 ? t('counter.tab.repark') : t('counter.park')}
        </Button>
      </Stack>
      <PartialPaymentDialog
        open={partial !== null}
        cart={cart}
        startWith={partial ?? undefined}
        onClose={() => setPartial(null)}
        onPay={sale.addPayment}
        onRepark={() => sale.newSale()}
        onComplete={() => void finish()}
      />
    </Stack>
  );
}

/** Says a ticket was put aside, with its slip at hand when something was paid on it. */
export function PutAsideNotice({ sale }: { sale: CounterSale }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const cart = sale.putBy;
  // The buttons that park can be far down the page.
  const box = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (cart) box.current?.scrollIntoView({ block: 'nearest' });
  }, [cart]);
  if (!cart) return null;
  const name = cart.note || (cart.walkIn ? t('counter.cart.walkIn') : cart.customerName);
  return (
    <Alert
      ref={box}
      severity="info"
      sx={{ scrollMarginTop: 80 }}
      action={
        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
          {cart.paid > 0 && <PrintTabButton id={cart.id} inherit />}
          <Button color="inherit" onClick={() => sale.setPutBy(null)} sx={big}>
            {t('common.actions.close')}
          </Button>
        </Stack>
      }
    >
      {cart.paid > 0
        ? t('counter.tab.parkedPaid', { id: cart.id, name, paid: fmt.money(cart.paid), left: fmt.money(cart.balanceDue) })
        : t('counter.tab.parked', { id: cart.id, name })}
    </Alert>
  );
}
