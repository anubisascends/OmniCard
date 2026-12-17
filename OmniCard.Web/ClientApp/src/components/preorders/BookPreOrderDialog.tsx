import { useEffect, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Autocomplete,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,
  InputAdornment,
  MenuItem,
  Stack,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import DeleteIcon from '@mui/icons-material/Delete';
import PersonAddIcon from '@mui/icons-material/PersonAdd';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { CustomerDto, PaymentTender, PreOrderableProductDto } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useFormatters } from '../../i18n/format';
import { SelectField } from '../SelectField';
import { NewCustomerDialog } from '../counter/CounterCart';
import { PreOrderProductPicker, useGameName } from './PreOrderParts';

interface Item {
  product: PreOrderableProductDto;
  quantity: number;
  price: string;
}

export const DEPOSIT_TENDERS: PaymentTender[] = ['Cash', 'Card', 'Check', 'StoreCredit', 'GiftCard', 'Other'];

const cents = (n: number) => Math.round(n * 100) / 100;

/**
 * Book a pre-order at the site: the customer, the sealed products at their shelf price (another price needs the
 * right to change prices, unless there is none yet), notes, and an optional deposit taken right after booking.
 */
export function BookPreOrderDialog({
  open,
  siteId,
  siteName,
  onClose,
  onBooked,
}: {
  open: boolean;
  siteId: number;
  siteName?: string;
  onClose: () => void;
  onBooked: (id: number, depositError: string | null) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const gameName = useGameName();
  const qc = useQueryClient();
  const { can } = usePermissions();
  const canPrice = can('sales.counter.price');
  const customers = useQuery({ queryKey: ['customers'], queryFn: api.customers, enabled: open });
  const [customer, setCustomer] = useState<CustomerDto | null>(null);
  const [newCustomerOpen, setNewCustomerOpen] = useState(false);
  const [picked, setPicked] = useState<PreOrderableProductDto | null>(null);
  const [quantity, setQuantity] = useState(1);
  const [items, setItems] = useState<Item[]>([]);
  const [notes, setNotes] = useState('');
  const [depositTender, setDepositTender] = useState<PaymentTender>('Cash');
  const [deposit, setDeposit] = useState('');
  const [depositReference, setDepositReference] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (!open) return;
    setCustomer(null);
    setPicked(null);
    setQuantity(1);
    setItems([]);
    setNotes('');
    setDepositTender('Cash');
    setDeposit('');
    setDepositReference('');
    setError(null);
  }, [open]);

  const add = () => {
    if (!picked || quantity < 1) return;
    setItems((list) => {
      const existing = list.find((i) => i.product.id === picked.id);
      if (existing) return list.map((i) => (i === existing ? { ...i, quantity: i.quantity + quantity } : i));
      return [...list, { product: picked, quantity, price: picked.shelfPrice != null ? String(picked.shelfPrice) : '' }];
    });
    setPicked(null);
    setQuantity(1);
  };

  const priceOf = (i: Item) => {
    const n = Number(i.price);
    return Number.isFinite(n) && n >= 0 ? cents(n) : 0;
  };
  const total = cents(items.reduce((s, i) => s + i.quantity * priceOf(i), 0));
  const depositAmount = Number(deposit) > 0 ? cents(Number(deposit)) : 0;
  const canBook = !busy && customer != null && items.length > 0 && depositAmount <= total;

  const book = async () => {
    if (!canBook || !customer) return;
    setBusy(true);
    setError(null);
    try {
      const booked = await api.preOrderCreate({
        siteId,
        customerId: customer.id,
        notes: notes.trim() || null,
        items: items.map((i) => ({
          productId: i.product.id,
          quantity: i.quantity,
          // Only a price that differs from the shelf price is sent.
          unitPrice: i.product.shelfPrice != null && priceOf(i) === i.product.shelfPrice ? null : priceOf(i),
        })),
      });
      let depositError: string | null = null;
      if (depositAmount > 0) {
        try {
          await api.preOrderPaymentAdd(booked.id, {
            tender: depositTender,
            amount: depositAmount,
            reference: depositReference.trim() || null,
          });
        } catch (e) {
          depositError = (e as Error).message;
        }
      }
      void qc.invalidateQueries({ queryKey: ['preorders'] });
      onBooked(booked.id, depositError);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };

  return (
    <Dialog open={open} onClose={busy ? undefined : onClose} fullWidth maxWidth="md">
      <DialogTitle>
        {t('preorders.bookDialog.title')}
        {siteName && (
          <Typography variant="body2" color="text.secondary">
            {t('preorders.bookDialog.atSite', { site: siteName })}
          </Typography>
        )}
      </DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <Stack direction="row" spacing={1} alignItems="flex-start">
            <Autocomplete
              sx={{ flexGrow: 1 }}
              size="small"
              options={customers.data ?? []}
              loading={customers.isLoading}
              value={customer}
              onChange={(_, c) => setCustomer(c)}
              getOptionLabel={(c) => c.name}
              isOptionEqualToValue={(a, b) => a.id === b.id}
              filterOptions={(opts, state) => {
                const q = state.inputValue.trim().toLowerCase();
                if (!q) return opts;
                return opts.filter((c) => [c.name, c.email, c.phone].some((v) => v?.toLowerCase().includes(q)));
              }}
              renderOption={(props, c) => (
                <li {...props} key={c.id}>
                  <Box>
                    <Typography variant="body2">{c.name}</Typography>
                    <Typography variant="caption" color="text.secondary">
                      {[c.phone, c.email].filter(Boolean).join(' · ')}
                    </Typography>
                  </Box>
                </li>
              )}
              renderInput={(params) => (
                <TextField
                  {...params}
                  required
                  autoFocus
                  label={t('preorders.bookDialog.customer')}
                  helperText={t('preorders.bookDialog.customerHint')}
                />
              )}
            />
            <Tooltip title={t('counter.cart.newCustomer')}>
              <IconButton onClick={() => setNewCustomerOpen(true)} aria-label={t('counter.cart.newCustomer')}>
                <PersonAddIcon />
              </IconButton>
            </Tooltip>
          </Stack>

          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} alignItems={{ sm: 'flex-start' }}>
            <PreOrderProductPicker value={picked} onChange={setPicked} />
            <TextField
              size="small"
              type="number"
              label={t('preorders.bookDialog.quantity')}
              value={quantity}
              onChange={(e) => setQuantity(Math.max(1, Math.floor(Number(e.target.value) || 1)))}
              slotProps={{ htmlInput: { min: 1 } }}
              sx={{ width: 90 }}
            />
            <Button variant="outlined" onClick={add} disabled={!picked}>
              {t('preorders.bookDialog.add')}
            </Button>
          </Stack>

          {items.length === 0 ? (
            <Typography variant="body2" color="text.secondary">
              {t('preorders.bookDialog.noItems')}
            </Typography>
          ) : (
            <Stack spacing={1}>
              {items.map((i) => {
                const locked = i.product.shelfPrice != null && !canPrice;
                return (
                  <Stack key={i.product.id} direction="row" spacing={1} alignItems="center">
                    <Box sx={{ flexGrow: 1, minWidth: 0 }}>
                      <Typography variant="body2" noWrap>
                        {i.product.name}
                      </Typography>
                      <Typography variant="caption" color="text.secondary">
                        {[gameName(i.product.game), i.product.setCode].filter(Boolean).join(' · ')}
                      </Typography>
                    </Box>
                    <TextField
                      size="small"
                      type="number"
                      label={t('preorders.bookDialog.quantity')}
                      value={i.quantity}
                      onChange={(e) => {
                        const q = Math.max(1, Math.floor(Number(e.target.value) || 1));
                        setItems((list) => list.map((x) => (x === i ? { ...x, quantity: q } : x)));
                      }}
                      slotProps={{ htmlInput: { min: 1 } }}
                      sx={{ width: 80 }}
                    />
                    <Tooltip title={locked ? t('preorders.bookDialog.priceLocked') : ''}>
                      <TextField
                        size="small"
                        type="number"
                        label={t('preorders.bookDialog.price')}
                        value={i.price}
                        disabled={locked}
                        error={i.price === ''}
                        placeholder={i.product.shelfPrice == null ? t('preorders.bookDialog.noPrice') : undefined}
                        onChange={(e) => setItems((list) => list.map((x) => (x === i ? { ...x, price: e.target.value } : x)))}
                        slotProps={{
                          htmlInput: { min: 0, step: 0.01 },
                          input: { startAdornment: <InputAdornment position="start">$</InputAdornment> },
                        }}
                        sx={{ width: 130 }}
                      />
                    </Tooltip>
                    <IconButton
                      size="small"
                      aria-label={t('common.actions.remove')}
                      onClick={() => setItems((list) => list.filter((x) => x !== i))}
                    >
                      <DeleteIcon fontSize="small" />
                    </IconButton>
                  </Stack>
                );
              })}
              <Typography variant="body2" textAlign="right" fontWeight={600}>
                {t('preorders.bookDialog.total', { amount: fmt.money(total) })}
              </Typography>
            </Stack>
          )}

          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
            <SelectField
              size="small"
              label={t('preorders.drawer.tender')}
              value={depositTender}
              onChange={(e) => setDepositTender(e.target.value as PaymentTender)}
              sx={{ minWidth: 150 }}
            >
              {DEPOSIT_TENDERS.map((tender) => (
                <MenuItem key={tender} value={tender}>
                  {t(`counter.tenders.${tender}`)}
                </MenuItem>
              ))}
            </SelectField>
            <TextField
              size="small"
              type="number"
              label={t('preorders.bookDialog.deposit')}
              value={deposit}
              error={depositAmount > total}
              onChange={(e) => setDeposit(e.target.value)}
              slotProps={{
                htmlInput: { min: 0, step: 0.01 },
                input: { startAdornment: <InputAdornment position="start">$</InputAdornment> },
              }}
              sx={{ width: 170 }}
            />
            {(depositTender === 'Card' || depositTender === 'GiftCard' || depositTender === 'Other') && (
              <TextField
                size="small"
                fullWidth
                required={depositTender === 'GiftCard'}
                label={depositTender === 'GiftCard' ? t('counter.pay.giftCardNumber') : t('preorders.drawer.reference')}
                value={depositReference}
                onChange={(e) => setDepositReference(e.target.value)}
                slotProps={{ htmlInput: { maxLength: 100 } }}
              />
            )}
          </Stack>

          <TextField
            size="small"
            label={t('preorders.bookDialog.notes')}
            value={notes}
            onChange={(e) => setNotes(e.target.value)}
            multiline
            minRows={2}
            slotProps={{ htmlInput: { maxLength: 1000 } }}
          />
          {error && <Alert severity="error">{error}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={busy}>
          {t('common.actions.cancel')}
        </Button>
        <Button variant="contained" disabled={!canBook} onClick={() => void book()}>
          {t('preorders.bookDialog.book')}
        </Button>
      </DialogActions>
      <NewCustomerDialog
        open={newCustomerOpen}
        onClose={() => setNewCustomerOpen(false)}
        onCreated={(c) => {
          setNewCustomerOpen(false);
          setCustomer(c);
        }}
      />
    </Dialog>
  );
}
