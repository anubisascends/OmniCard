import { useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Autocomplete,
  Box,
  Button,
  Checkbox,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  FormControlLabel,
  IconButton,
  Paper,
  Stack,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import DeleteIcon from '@mui/icons-material/Delete';
import PersonAddIcon from '@mui/icons-material/PersonAdd';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { CounterCartDto, CounterCartUpdateRequest, CounterLineDto, CounterLineUpdateRequest, CustomerDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { languageName } from '../../lib/languageName';
import { CommitField } from './CommitField';
import { whereKept } from './CounterStockSearch';
import { cartDue } from '../../lib/tickets';
import { CartRewards } from '../rewards/CartRewards';
import { usePointsText } from '../rewards/useRewards';

/** Who may change what in the cart (the server checks the same rules). */
export interface CounterRights {
  canDiscount: boolean;
  canPrice: boolean;
}

/**
 * The cart: who's buying, each line with its quantity, price, discount and tax, the cart discount and the
 * totals the receipt will show. Every edit goes to the server, which sends back the recalculated cart.
 */
export function CounterCart({
  cart,
  rights,
  busy,
  walkInId,
  onLine,
  onRemove,
  onCart,
  onCustomer,
  onPoints,
}: {
  cart: CounterCartDto;
  rights: CounterRights;
  busy: boolean;
  walkInId: number | null;
  onLine: (lineId: number, change: CounterLineUpdateRequest) => void;
  onRemove: (lineId: number) => void;
  onCart: (change: CounterCartUpdateRequest) => void;
  onCustomer: (customerId: number | null) => void;
  onPoints: (change: { points: number } | { credit: number }) => void;
}) {
  const { t } = useTranslation();
  return (
    <Stack spacing={1.5}>
      <CounterCustomerField cart={cart} walkInId={walkInId} onCustomer={onCustomer} />
      <Divider />
      {cart.lines.length === 0 ? (
        <Typography variant="body2" color="text.secondary" sx={{ py: 3, textAlign: 'center' }}>
          {t('counter.cart.empty')}
        </Typography>
      ) : (
        <Stack spacing={1} divider={<Divider flexItem />}>
          {cart.lines.map((line) => (
            <CartLine key={line.id} line={line} rights={rights} busy={busy} onLine={onLine} onRemove={onRemove} />
          ))}
        </Stack>
      )}

      <Divider />
      <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
        <Typography variant="body2" sx={{ flexGrow: 1 }}>
          {t('counter.cart.cartDiscount')}
        </Typography>
        <CommitField
          percent
          label="%"
          value={cart.cartDiscountPercent ?? null}
          disabled={busy || !rights.canDiscount}
          onCommit={(v) => onCart({ discountPercent: v, discountAmount: 0 })}
        />
        <CommitField
          money
          label={t('counter.cart.amountOff')}
          width={110}
          value={cart.cartDiscountPercent == null && cart.cartDiscountAmount ? cart.cartDiscountAmount : null}
          disabled={busy || !rights.canDiscount}
          onCommit={(v) => onCart({ discountPercent: null, discountAmount: v ?? 0 })}
        />
      </Stack>
      <FormControlLabel
        control={
          <Checkbox
            size="small"
            checked={cart.taxExempt}
            disabled={busy || (!cart.taxExempt && !rights.canDiscount)}
            onChange={(e) => onCart({ taxExempt: e.target.checked })}
          />
        }
        label={<Typography variant="body2">{t('counter.cart.noTax')}</Typography>}
      />

      <CartRewards cart={cart} busy={busy} onPoints={onPoints} />
      <CounterTotals cart={cart} />
    </Stack>
  );
}

/** Who's buying: pick a customer (by name, phone or email), make one, or leave it as the walk-in. Shows their store
 * credit and whether they're tax-exempt. */
export function CounterCustomerField({
  cart,
  walkInId,
  onCustomer,
}: {
  cart: CounterCartDto;
  walkInId: number | null;
  onCustomer: (customerId: number | null) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const pointsText = usePointsText();
  const customers = useQuery({ queryKey: ['customers'], queryFn: api.customers });
  const [newCustomerOpen, setNewCustomerOpen] = useState(false);
  const options = (customers.data ?? []).filter((c) => c.id !== walkInId);
  const selected = cart.walkIn ? null : (options.find((c) => c.id === cart.customerId) ?? null);
  return (
    <>
      <Stack direction="row" spacing={1} alignItems="flex-start">
        <Autocomplete
          sx={{ flexGrow: 1 }}
          size="small"
          options={options}
          loading={customers.isLoading}
          value={selected}
          onChange={(_, c) => onCustomer(c?.id ?? null)}
          getOptionLabel={(c) => c.name}
          isOptionEqualToValue={(a, b) => a.id === b.id}
          filterOptions={(opts, state) => {
            const q = state.inputValue.trim().toLowerCase();
            if (!q) return opts;
            return opts.filter((c) =>
              [c.name, c.email, c.phone].some((v) => v?.toLowerCase().includes(q)),
            );
          }}
          renderOption={(props, c) => (
            <li {...props} key={c.id}>
              <Box>
                <Typography variant="body2">{c.name}</Typography>
                <Typography variant="caption" color="text.secondary">
                  {[c.phone, c.email].filter(Boolean).join(' · ')}
                  {c.storeCredit ? ` · ${t('counter.cart.credit', { amount: fmt.money(c.storeCredit) })}` : ''}
                  {c.points ? ` · ${pointsText('points', c.points)}` : ''}
                  {c.rewardLevel ? ` · ${c.rewardLevel.name}` : ''}
                </Typography>
              </Box>
            </li>
          )}
          renderInput={(params) => (
            <TextField
              {...params}
              label={t('counter.cart.customer')}
              placeholder={t('counter.cart.walkIn')}
              InputLabelProps={{ ...params.InputLabelProps, shrink: true }}
            />
          )}
        />
        <Tooltip title={t('counter.cart.newCustomer')}>
          <IconButton onClick={() => setNewCustomerOpen(true)} aria-label={t('counter.cart.newCustomer')}>
            <PersonAddIcon />
          </IconButton>
        </Tooltip>
      </Stack>
      {(!cart.walkIn && (cart.customerCredit ?? 0) > 0) || cart.customerTaxExempt ? (
        <Stack direction="row" spacing={1}>
          {!cart.walkIn && (cart.customerCredit ?? 0) > 0 && (
            <Chip size="small" color="success" variant="outlined" label={t('counter.cart.credit', { amount: fmt.money(cart.customerCredit!) })} />
          )}
          {cart.customerTaxExempt && <Chip size="small" variant="outlined" label={t('sales.customers.taxExempt')} />}
        </Stack>
      ) : null}

      <NewCustomerDialog
        open={newCustomerOpen}
        onClose={() => setNewCustomerOpen(false)}
        onCreated={(c) => {
          setNewCustomerOpen(false);
          onCustomer(c.id);
        }}
      />
    </>
  );
}

/** The totals the receipt will show: subtotal, discounts, tax (one row per rate) and the total; with earlier payments or
 * reward points on the sale, what they pay and what's left. */
export function CounterTotals({ cart, big }: { cart: CounterCartDto; big?: boolean }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const pointsText = usePointsText();
  const redeemed = cart.rewards?.redeemCredit ?? 0;
  const partly = redeemed > 0 || cart.paid > 0;
  const discountTotal = cart.lineDiscounts + cart.cartDiscount;
  // Departments with their own tax rate: one tax row per rate.
  const taxGroups = cart.taxGroups ?? [];
  const byRate = !cart.taxExempt && taxGroups.length > 1;
  return (
    <Paper variant="outlined" sx={{ p: 1.5 }}>
      <TotalRow label={t('counter.cart.subtotal')} value={fmt.money(cart.subtotal)} />
      {discountTotal > 0 && <TotalRow label={t('counter.cart.discounts')} value={fmt.money(-discountTotal)} />}
      {!cart.pricesIncludeTax &&
        (byRate ? (
          taxGroups.map((g) => (
            <TotalRow
              key={g.ratePercent}
              label={t('counter.cart.taxLine', { label: cart.taxLabel, rate: fmt.number(g.ratePercent) })}
              value={fmt.money(g.tax)}
            />
          ))
        ) : (
          <TotalRow
            label={
              cart.taxExempt
                ? t('counter.cart.taxExempt', { label: cart.taxLabel })
                : t('counter.cart.taxLine', { label: cart.taxLabel, rate: fmt.number(taxGroups[0]?.ratePercent ?? cart.taxRate) })
            }
            value={fmt.money(cart.tax)}
          />
        ))}
      <TotalRow label={t('counter.cart.total')} value={fmt.money(cart.total)} big huge={big && !partly} />
      {cart.pricesIncludeTax &&
        cart.tax > 0 &&
        (byRate ? taxGroups : [{ ratePercent: taxGroups[0]?.ratePercent ?? cart.taxRate, tax: cart.tax }]).map((g) => (
          <TotalRow
            key={g.ratePercent}
            label={t('counter.cart.includedTax', { label: cart.taxLabel, rate: fmt.number(g.ratePercent) })}
            value={fmt.money(g.tax)}
          />
        ))}
      {cart.paid > 0 && <TotalRow label={t('counter.tab.paidSoFar')} value={fmt.money(-cart.paid)} />}
      {redeemed > 0 && <TotalRow label={pointsText('checkout.row', cart.rewards!.redeemPoints)} value={fmt.money(-redeemed)} />}
      {partly && (
        <TotalRow
          label={cart.overpaid > 0 ? t('counter.tab.overpaidRow') : t('counter.tab.balanceDue')}
          value={fmt.money(cart.overpaid > 0 ? cart.overpaid : cartDue(cart))}
          big
          huge={big}
        />
      )}
    </Paper>
  );
}

function TotalRow({ label, value, big, huge }: { label: string; value: string; big?: boolean; huge?: boolean }) {
  const variant = huge ? 'h4' : big ? 'h6' : 'body2';
  return (
    <Stack direction="row" justifyContent="space-between" alignItems="baseline" sx={big ? { mt: 0.5 } : undefined}>
      <Typography variant={variant}>{label}</Typography>
      <Typography variant={variant} fontWeight={huge ? 600 : undefined}>{value}</Typography>
    </Stack>
  );
}

function CartLine({
  line,
  rights,
  busy,
  onLine,
  onRemove,
}: {
  line: CounterLineDto;
  rights: CounterRights;
  busy: boolean;
  onLine: (lineId: number, change: CounterLineUpdateRequest) => void;
  onRemove: (lineId: number) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const giftCard = line.category === 'GiftCard';
  // Anyone may price something that has no price yet; changing a set price needs the permission.
  const canPrice = giftCard || rights.canPrice || !!line.unpriced || !!line.adHoc;
  const details = giftCard
    ? [line.giftCardCode]
    : [
        line.set,
        line.condition,
        line.language && line.language !== 'en' ? languageName(t, line.language) : null,
        line.foilType ?? (line.isFoil ? t('counter.cart.foil') : null),
        line.adHoc
          ? t('register.ticket.adHoc')
          : line.category !== 'Single'
            ? t(`inventory.categories.${line.category}`, { defaultValue: line.category })
            : null,
        line.adHoc ? null : line.department,
      ];
  const where = giftCard ? '' : whereKept(t, line);
  return (
    <Box>
      <Stack direction="row" spacing={1} alignItems="flex-start">
        <Box sx={{ flexGrow: 1, minWidth: 0 }}>
          <Typography variant="body2" fontWeight={500}>
            {line.name}
            {line.isFoil ? ' ✦' : ''}
          </Typography>
          <Typography variant="caption" color="text.secondary" component="div">
            {details.filter(Boolean).join(' · ')}
          </Typography>
          {where && (
            <Typography variant="caption" color="text.secondary" component="div">
              {where}
            </Typography>
          )}
        </Box>
        <Typography variant="body2" fontWeight={500} sx={{ whiteSpace: 'nowrap' }}>
          {fmt.money(line.net)}
        </Typography>
        <IconButton size="small" disabled={busy} onClick={() => onRemove(line.id)} aria-label={t('common.actions.remove')}>
          <DeleteIcon fontSize="small" />
        </IconButton>
      </Stack>
      <Stack direction="row" spacing={1} alignItems="center" sx={{ mt: 0.75 }} flexWrap="wrap" useFlexGap>
        {!giftCard && (
          <CommitField
            integer
            min={1}
            width={70}
            label={t('counter.cart.qty')}
            value={line.quantity}
            disabled={busy}
            onCommit={(v) => v != null && onLine(line.id, { quantity: v })}
          />
        )}
        <CommitField
          money
          width={110}
          label={giftCard ? t('counter.giftCards.amount') : t('counter.cart.each')}
          value={line.unitPrice}
          disabled={busy || !canPrice}
          onCommit={(v) => v != null && onLine(line.id, { unitPrice: v })}
          sx={line.priceOverridden ? { width: 110, '& input': { fontStyle: 'italic' } } : { width: 110 }}
        />
        {!giftCard && (
          <CommitField
            money
            width={100}
            label={t('counter.cart.lineDiscount')}
            value={line.discount || null}
            disabled={busy || !rights.canDiscount}
            onCommit={(v) => onLine(line.id, { discount: v ?? 0 })}
          />
        )}
        {!giftCard && (
          <FormControlLabel
            sx={{ ml: 0 }}
            control={
              <Checkbox
                size="small"
                checked={line.taxable}
                // Taking the tax off is a discount; putting it back isn't.
                disabled={busy || (line.taxable && !rights.canDiscount)}
                onChange={(e) => onLine(line.id, { taxable: e.target.checked })}
              />
            }
            label={<Typography variant="caption">{t('counter.cart.taxable')}</Typography>}
          />
        )}
        {line.priceOverridden && (
          <Chip size="small" variant="outlined" label={t('counter.cart.priceChanged')} />
        )}
        {line.cartShare > 0 && (
          <Typography variant="caption" color="text.secondary">
            {t('counter.cart.cartShare', { amount: fmt.money(-line.cartShare) })}
          </Typography>
        )}
      </Stack>
    </Box>
  );
}

/** A quick new customer from the counter: a name, and optionally how to reach them. */
export function NewCustomerDialog({
  open,
  onClose,
  onCreated,
}: {
  open: boolean;
  onClose: () => void;
  onCreated: (customer: CustomerDto) => void;
}) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [email, setEmail] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const save = async () => {
    if (!name.trim()) return;
    setBusy(true);
    setError(null);
    try {
      const created = await api.customerCreate({
        name: name.trim(),
        phone: phone.trim() || null,
        email: email.trim() || null,
      });
      await qc.invalidateQueries({ queryKey: ['customers'] });
      setName('');
      setPhone('');
      setEmail('');
      onCreated(created);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>{t('counter.cart.newCustomer')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <TextField autoFocus required label={t('common.labels.name')} value={name} onChange={(e) => setName(e.target.value)} />
          <TextField label={t('common.labels.phone')} value={phone} onChange={(e) => setPhone(e.target.value)} />
          <TextField label={t('common.labels.email')} value={email} onChange={(e) => setEmail(e.target.value)} />
          {error && (
            <Typography color="error" variant="body2">
              {error}
            </Typography>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={!name.trim() || busy} onClick={() => void save()}>
          {t('common.actions.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
