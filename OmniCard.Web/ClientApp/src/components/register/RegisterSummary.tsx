import { useState } from 'react';
import { Box, Button, Divider, Stack } from '@mui/material';
import PaymentsIcon from '@mui/icons-material/Payments';
import { useTranslation } from 'react-i18next';
import type { CounterCartDto, CounterCartUpdateRequest } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { CounterCustomerField, CounterTotals, type CounterRights } from '../counter/CounterCart';
import { CartRewards, cartDue } from '../rewards/CartRewards';
import { KeypadDialog, touchSx } from './TouchKeypad';

/**
 * The register's right-hand pane: who's buying and their reward points, the totals, the sale discount and tax switch, and the big Pay
 * button. Park and Void ticket sit at the bottom, well away from Pay.
 */
export function RegisterSummary({
  cart,
  rights,
  busy,
  walkInId,
  onCart,
  onCustomer,
  onPoints,
  onPay,
  onPark,
  onVoid,
}: {
  cart: CounterCartDto;
  rights: CounterRights;
  busy: boolean;
  walkInId: number | null;
  onCart: (change: CounterCartUpdateRequest) => void;
  onCustomer: (customerId: number | null) => void;
  onPoints: (change: { points: number } | { credit: number }) => void;
  onPay: () => void;
  onPark: () => void;
  onVoid: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [discount, setDiscount] = useState<'percent' | 'amount' | null>(null);
  const big = { minHeight: 48, ...touchSx };
  const hasDiscount = cart.cartDiscountPercent != null || cart.cartDiscountAmount > 0;
  const empty = cart.lines.length === 0;

  return (
    <Stack spacing={1.5}>
      <CounterCustomerField cart={cart} walkInId={walkInId} onCustomer={onCustomer} />
      <CartRewards cart={cart} busy={busy} onPoints={onPoints} />
      <CounterTotals cart={cart} big />

      <Stack direction="row" spacing={1}>
        <Button
          variant={cart.cartDiscountPercent != null ? 'contained' : 'outlined'}
          disabled={busy || empty || !rights.canDiscount}
          onClick={() => setDiscount('percent')}
          sx={{ ...big, flex: 1 }}
        >
          {cart.cartDiscountPercent != null
            ? t('register.summary.percentOffValue', { percent: fmt.percent(cart.cartDiscountPercent / 100) })
            : t('register.summary.percentOff')}
        </Button>
        <Button
          variant={cart.cartDiscountPercent == null && cart.cartDiscountAmount > 0 ? 'contained' : 'outlined'}
          disabled={busy || empty || !rights.canDiscount}
          onClick={() => setDiscount('amount')}
          sx={{ ...big, flex: 1 }}
        >
          {cart.cartDiscountPercent == null && cart.cartDiscountAmount > 0
            ? t('register.summary.amountOffValue', { amount: fmt.money(cart.cartDiscountAmount) })
            : t('register.summary.amountOff')}
        </Button>
        <Button
          variant={cart.taxExempt ? 'contained' : 'outlined'}
          color={cart.taxExempt ? 'warning' : 'primary'}
          // Taking the tax off is a discount; putting it back isn't.
          disabled={busy || empty || (!cart.taxExempt && !rights.canDiscount)}
          onClick={() => onCart({ taxExempt: !cart.taxExempt })}
          sx={{ ...big, flex: 1 }}
        >
          {cart.taxExempt ? t('register.summary.taxOff') : t('register.summary.noTax')}
        </Button>
      </Stack>

      <Button
        variant="contained"
        size="large"
        startIcon={<PaymentsIcon />}
        disabled={busy || empty}
        onClick={onPay}
        sx={{ minHeight: 80, fontSize: '1.5rem', fontWeight: 700, ...touchSx }}
      >
        {t('counter.pay.button', { amount: fmt.money(cartDue(cart)) })}
      </Button>

      {/* Destructive actions: apart from Pay, at the bottom. */}
      <Box sx={{ pt: 3 }}>
        <Divider sx={{ mb: 1.5 }} />
        <Stack direction="row" spacing={2} justifyContent="space-between">
          <Button variant="outlined" disabled={busy || empty} onClick={onPark} sx={big}>
            {t('counter.park')}
          </Button>
          <Button variant="outlined" color="error" disabled={busy} onClick={onVoid} sx={big}>
            {t('register.summary.voidTicket')}
          </Button>
        </Stack>
      </Box>

      <KeypadDialog
        open={discount != null}
        title={discount === 'percent' ? t('register.summary.percentOffTitle') : t('register.summary.amountOffTitle')}
        mode={discount === 'percent' ? 'percent' : 'money'}
        value={discount === 'percent' ? (cart.cartDiscountPercent ?? 0) : cart.cartDiscountPercent == null ? cart.cartDiscountAmount : 0}
        max={discount === 'percent' ? 100 : undefined}
        allowZero
        extraAction={
          hasDiscount
            ? {
                label: t('register.summary.noDiscount'),
                onClick: () => {
                  setDiscount(null);
                  onCart({ discountPercent: null, discountAmount: 0 });
                },
              }
            : undefined
        }
        onClose={() => setDiscount(null)}
        onSubmit={(value) => {
          const kind = discount;
          setDiscount(null);
          if (kind === 'percent') onCart(value > 0 ? { discountPercent: value, discountAmount: 0 } : { discountPercent: null, discountAmount: 0 });
          else onCart({ discountPercent: null, discountAmount: value });
        }}
      />
    </Stack>
  );
}
