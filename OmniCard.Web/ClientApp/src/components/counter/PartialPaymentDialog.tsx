import { useEffect, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Stack,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from '@mui/material';
import ReceiptLongIcon from '@mui/icons-material/ReceiptLong';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { CounterCartDto, CounterPartialPaymentRequest, CounterPaymentResultDto, PaymentTender } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { pointsFor } from '../../lib/rewardMath';
import { cartDue, shareOf } from '../../lib/tickets';
import { KeypadDisplay, TouchKeypad, pressKey, touchSx } from '../register/TouchKeypad';
import { usePointsText } from '../rewards/useRewards';

const TENDERS: PaymentTender[] = ['Cash', 'Card', 'Check', 'StoreCredit', 'GiftCard', 'RewardPoints', 'Other'];
const MAX_DIGITS = 8;
const big = { minHeight: 48, ...touchSx };
const next = { minHeight: 64, fontSize: '1.2rem', ...touchSx };
const cents = (n: number) => Math.round(n * 100) / 100;

/**
 * Takes part of what's due on a ticket (a customer's tab): pick how it's paid, type an amount on the keypad (or the
 * keyboard) or tap a share of the balance, and it's recorded at once. The ticket stays open; the dialog then shows the
 * change and what's left, and offers to print the tab's slip, put the ticket back with the parked ones, or finish the
 * sale when nothing is left.
 */
export function PartialPaymentDialog({
  open,
  cart,
  startWith = 'Cash',
  onClose,
  onPay,
  onRepark,
  onComplete,
}: {
  open: boolean;
  /** The tender picked when it opens. */
  startWith?: PaymentTender;
  cart: CounterCartDto;
  onClose: () => void;
  /** Records the payment; rejects when the server refused (the message is shown). */
  onPay: (body: CounterPartialPaymentRequest) => Promise<CounterPaymentResultDto>;
  onRepark: () => void;
  onComplete: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const pointsText = usePointsText();
  const [tender, setTender] = useState<PaymentTender>('Cash');
  // Cents: what goes toward the ticket, and the cash handed over when that's more.
  const [units, setUnits] = useState(0);
  const [handed, setHanded] = useState(0);
  const [typing, setTyping] = useState<'amount' | 'handed'>('amount');
  const [reference, setReference] = useState('');
  const [card, setCard] = useState<{ balance: number | null; error: string | null } | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [taken, setTaken] = useState<{ amount: number; change: number } | null>(null);

  const pickTender = (value: PaymentTender) => {
    setTender(value);
    setHanded(0);
    setTyping('amount');
    setReference('');
    setCard(null);
    setError(null);
  };
  useEffect(() => {
    if (!open) return;
    pickTender(startWith);
    setUnits(0);
    setTaken(null);
  }, [open, startWith]);

  const due = cart.balanceDue;
  const credit = cart.walkIn ? 0 : (cart.customerCredit ?? 0);
  const rewards = cart.rewards;
  const pointsMax = rewards?.allowRedemption ? rewards.maxCredit : 0;
  // The most this tender can put toward the ticket.
  const most =
    tender === 'StoreCredit'
      ? Math.min(due, credit)
      : tender === 'RewardPoints'
        ? Math.min(due, pointsMax)
        : tender === 'GiftCard' && card?.balance != null
          ? Math.min(due, card.balance)
          : due;

  const typed = units / 100;
  const cash = tender === 'Cash';
  // Cash over the balance is handed over: the rest is change.
  const amount = cash ? Math.min(typed, due) : typed;
  const given = cash ? Math.max(handed / 100, typed) : typed;
  const change = cash ? cents(given - amount) : 0;
  const pointsCost = tender === 'RewardPoints' && rewards ? pointsFor(typed, rewards.pointsPerDollar) : 0;

  const findProblem = (): string | null => {
    if (cash) return handed > 0 && handed / 100 < amount ? t('counter.tab.handedShort') : null;
    if (typed > due) return t('counter.tab.tooMuch', { amount: fmt.money(due) });
    if (typed > most) {
      if (tender === 'StoreCredit') return t('counter.pay.creditShort', { amount: fmt.money(credit) });
      if (tender === 'RewardPoints') return t('rewards.pay.tooMuch', { amount: fmt.money(pointsMax) });
      return t('counter.pay.giftCardShort');
    }
    if (rewards && pointsCost > 0 && pointsCost < rewards.minimumPoints)
      return pointsText('pay.tooFew', rewards.minimumPoints, { amount: fmt.money(rewards.minimumPoints / rewards.pointsPerDollar) });
    return null;
  };
  const problem = findProblem();
  const valid = amount > 0 && !problem && !card?.error && (tender !== 'GiftCard' || reference.trim().length >= 6);

  const checkGiftCard = async () => {
    const code = reference.trim();
    if (tender !== 'GiftCard' || code.length < 6) return;
    try {
      const found = await api.giftCard(code);
      setCard(found.disabled ? { balance: null, error: t('counter.pay.giftCardDisabled') } : { balance: found.balance, error: null });
    } catch (e) {
      setCard({ balance: null, error: (e as Error).message });
    }
  };

  const pay = async () => {
    if (!valid || busy) return;
    setBusy(true);
    setError(null);
    try {
      const result = await onPay({
        tender,
        amount,
        tendered: cash && given > amount ? given : null,
        reference: reference.trim() || null,
      });
      setTaken({ amount, change: result.change });
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };

  // The keypad types into the box that's picked: the payment, or the cash handed over.
  const setTyped = cash && typing === 'handed' ? setHanded : setUnits;
  const typedUnits = cash && typing === 'handed' ? handed : units;
  const choose = (value: number) => {
    setTyping('amount');
    setUnits(Math.round(Math.min(value, most) * 100));
  };

  const referenceLabel: Partial<Record<PaymentTender, string>> = {
    Cash: t('counter.tab.note'),
    Card: t('counter.pay.cardReference'),
    Check: t('counter.pay.checkReference'),
    GiftCard: t('counter.pay.giftCardNumber'),
    Other: t('counter.pay.otherReference'),
  };

  if (taken) {
    const left = cartDue(cart);
    return (
      <Dialog open={open} onClose={onClose} fullWidth maxWidth="xs">
        <DialogTitle>{t('counter.tab.takenTitle', { amount: fmt.money(taken.amount) })}</DialogTitle>
        <DialogContent>
          <Stack spacing={1.5}>
            {taken.change > 0 && (
              <Alert severity="success" icon={false}>
                <Typography variant="h4">{t('counter.done.change', { amount: fmt.money(taken.change) })}</Typography>
              </Alert>
            )}
            <Stack direction="row" justifyContent="space-between">
              <Typography>{t('counter.tab.paidSoFar')}</Typography>
              <Typography>{fmt.money(cart.paid)}</Typography>
            </Stack>
            <Stack direction="row" justifyContent="space-between" alignItems="baseline">
              <Typography variant="h6">{t('counter.tab.balanceDue')}</Typography>
              <Typography variant="h4">{fmt.money(left)}</Typography>
            </Stack>
            {left === 0 && <Typography color="success.main">{t('counter.tab.nothingLeft')}</Typography>}
            <Button
              variant="outlined"
              startIcon={<ReceiptLongIcon />}
              component="a"
              href={api.counterTabUrl(cart.id)}
              target="_blank"
              rel="noopener"
              sx={big}
            >
              {t('counter.tab.print')}
            </Button>
            <Button
              variant="contained"
              size="large"
              onClick={() => {
                onClose();
                (left === 0 ? onComplete : onRepark)();
              }}
              sx={next}
            >
              {left === 0 ? t('counter.pay.complete') : t('counter.tab.repark')}
            </Button>
            <Button onClick={onClose} sx={big}>
              {t('counter.tab.keepOpen')}
            </Button>
          </Stack>
        </DialogContent>
      </Dialog>
    );
  }

  return (
    <Dialog
      open={open}
      onClose={busy ? undefined : onClose}
      fullWidth
      maxWidth="md"
      onKeyDown={(e) => {
        const target = e.target as HTMLElement;
        // What's typed in a text box stays there.
        if (target.closest('input, textarea')) return;
        if (/^\d$/.test(e.key)) setTyped((u) => pressKey(u, e.key, MAX_DIGITS));
        else if (e.key === 'Backspace') setTyped((u) => pressKey(u, 'back', MAX_DIGITS));
        // Enter on a focused button presses that button.
        else if (e.key === 'Enter' && !target.closest('button')) {
          e.preventDefault();
          void pay();
        } else return;
        e.stopPropagation();
      }}
    >
      <DialogTitle>{t('counter.tab.partialTitle')}</DialogTitle>
      <DialogContent>
        {/* Side by side, so the keypad and the amount are in sight on a tablet without scrolling. */}
        <Box sx={{ display: 'grid', gap: 2, pt: 0.5, gridTemplateColumns: { xs: '1fr', sm: 'repeat(2, minmax(0, 1fr))' } }}>
          <Stack spacing={1.5}>
            <Stack direction="row" justifyContent="space-between" alignItems="baseline">
              <Typography color="text.secondary">{t('counter.tab.balanceDue')}</Typography>
              <Typography variant="h5">{fmt.money(due)}</Typography>
            </Stack>
            <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
              {TENDERS.filter((x) => (x !== 'RewardPoints' || pointsMax > 0) && (x !== 'StoreCredit' || credit > 0)).map((x) => (
                <Button
                  key={x}
                  variant={x === tender ? 'contained' : 'outlined'}
                  aria-pressed={x === tender}
                  onClick={() => x !== tender && pickTender(x)}
                  sx={{ ...big, flex: '1 1 30%' }}
                >
                  {x === 'StoreCredit'
                    ? t('counter.pay.storeCreditWithBalance', { amount: fmt.money(credit) })
                    : x === 'RewardPoints'
                      ? t('rewards.pay.tender', { amount: fmt.money(pointsMax) })
                      : t(`counter.tenders.${x}`)}
                </Button>
              ))}
            </Stack>
            {cash && (
              <ToggleButtonGroup
                exclusive
                fullWidth
                value={typing}
                onChange={(_, value: 'amount' | 'handed' | null) => value && setTyping(value)}
              >
                <ToggleButton value="amount" sx={big}>
                  {t('counter.tab.towardTicket')}
                </ToggleButton>
                <ToggleButton value="handed" sx={big}>
                  {t('counter.pay.cashHanded')}
                </ToggleButton>
              </ToggleButtonGroup>
            )}
            {referenceLabel[tender] && (
              <TextField
                label={referenceLabel[tender]}
                value={reference}
                required={tender === 'GiftCard'}
                onChange={(e) => {
                  setReference(e.target.value);
                  setCard(null);
                }}
                onBlur={() => void checkGiftCard()}
                onKeyDown={(e) => {
                  if (e.key !== 'Enter') return;
                  e.preventDefault();
                  void checkGiftCard();
                }}
                error={!!card?.error}
                helperText={card?.error ?? (card?.balance != null ? t('counter.pay.giftCardBalance', { amount: fmt.money(card.balance) }) : undefined)}
                slotProps={{ htmlInput: { maxLength: tender === 'GiftCard' ? 40 : 100 } }}
              />
            )}
            {problem && <Alert severity="warning">{problem}</Alert>}
            {error && <Alert severity="error">{error}</Alert>}
          </Stack>
          <Stack spacing={1.5}>
            <KeypadDisplay units={typedUnits} mode="money" />
            {cash && typing === 'handed' && (
              <Typography variant="body2" color="text.secondary" textAlign="right">
                {t('counter.tab.towardAmount', { amount: fmt.money(amount) })}
              </Typography>
            )}
            {change > 0 && (
              <Typography variant="h6" color="success.main" textAlign="right">
                {t('counter.done.change', { amount: fmt.money(change) })}
              </Typography>
            )}
            {pointsCost > 0 && rewards && (
              <Typography variant="body2" color="text.secondary" textAlign="right">
                {pointsText('pay.costs', pointsCost, { balance: fmt.number(rewards.balance) })}
              </Typography>
            )}
            <Stack direction="row" spacing={1}>
              {[25, 50, 75, 100].map((percent) => (
                <Button
                  key={percent}
                  variant="outlined"
                  onClick={() => choose(shareOf(due, percent))}
                  sx={{ ...big, flex: 1, minWidth: 0 }}
                >
                  {percent === 100 ? t('counter.tab.all') : fmt.percent(percent / 100)}
                </Button>
              ))}
            </Stack>
            <TouchKeypad units={typedUnits} onChange={setTyped} mode="money" maxDigits={MAX_DIGITS} />
          </Stack>
        </Box>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2, gap: 1, ...touchSx }}>
        <Button onClick={onClose} disabled={busy} sx={big}>
          {t('common.actions.cancel')}
        </Button>
        <Button variant="contained" disabled={!valid || busy} onClick={() => void pay()} sx={{ ...big, minWidth: 160 }}>
          {amount > 0 ? t('counter.tab.take', { amount: fmt.money(amount) }) : t('counter.tab.takePayment')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
