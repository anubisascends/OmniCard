import { useState } from 'react';
import { Box, Button, Divider, Stack } from '@mui/material';
import { useTranslation } from 'react-i18next';
import type { CounterCartDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { CounterCustomerField, CounterTotals, type CounterRights } from '../counter/CounterCart';
import { TicketActions, TicketNameField, TicketPayments } from '../counter/TicketPaying';
import type { CounterSale } from '../counter/useCounterSale';
import { CartRewards } from '../rewards/CartRewards';
import { KeypadDialog, touchSx } from './TouchKeypad';

/**
 * The register's right-hand pane: who's buying and their reward points, the ticket's name, the totals, what was paid so
 * far, the sale discount and tax switch, and the big Pay button with Partial payment and Park under it. Void ticket sits
 * alone at the bottom, well away from them.
 */
export function RegisterSummary({
  sale,
  cart,
  rights,
  onPay,
  onVoid,
}: {
  sale: CounterSale;
  cart: CounterCartDto;
  rights: CounterRights;
  onPay: () => void;
  onVoid: () => void;
}) {
  const { busy, onCart } = sale;
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [discount, setDiscount] = useState<'percent' | 'amount' | null>(null);
  const big = { minHeight: 48, ...touchSx };
  const hasDiscount = cart.cartDiscountPercent != null || cart.cartDiscountAmount > 0;
  const empty = cart.lines.length === 0;

  return (
    <Stack spacing={1.5}>
      <CounterCustomerField cart={cart} walkInId={sale.walkInId} onCustomer={sale.onCustomer} />
      <CartRewards cart={cart} busy={busy} onPoints={sale.onPoints} />
      <TicketNameField sale={sale} cart={cart} />
      <CounterTotals cart={cart} big />
      <TicketPayments sale={sale} cart={cart} />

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

      <TicketActions sale={sale} cart={cart} huge onPay={onPay} />

      {/* Destructive: apart from everything else, at the bottom. */}
      <Box sx={{ pt: 3 }}>
        <Divider sx={{ mb: 1.5 }} />
        <Button variant="outlined" color="error" disabled={busy} onClick={onVoid} sx={big}>
          {t('register.summary.voidTicket')}
        </Button>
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
