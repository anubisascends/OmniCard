import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  Drawer,
  FormControlLabel,
  IconButton,
  InputAdornment,
  MenuItem,
  Stack,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import CloseIcon from '@mui/icons-material/Close';
import DeleteIcon from '@mui/icons-material/Delete';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { PaymentTender, PreOrderDto, PreOrderItemDto, PreOrderPickUpResultDto, PreOrderableProductDto } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useCanOrAsk, useManagerApproval } from '../staff/ManagerApproval';
import { useFormatters } from '../../i18n/format';
import { SelectField } from '../SelectField';
import { dayOnly } from '../purchasing/SupplierDialog';
import { DEPOSIT_TENDERS } from './BookPreOrderDialog';
import { PickUpDialog } from './PickUpDialog';
import { PreOrderProductPicker, PreOrderStatusChip, useGameName } from './PreOrderParts';

const cents = (n: number) => Math.round(n * 100) / 100;

/** One pre-order: its products (set aside where, waiting, on order), money, notes, and what can be done with it. */
export function PreOrderDrawer({
  preOrderId,
  onClose,
  onPickedUp,
}: {
  preOrderId: number | null;
  onClose: () => void;
  onPickedUp?: (result: PreOrderPickUpResultDto) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { can } = usePermissions();
  const query = useQuery({
    queryKey: ['preorder', preOrderId],
    queryFn: () => api.preOrder(preOrderId!),
    enabled: preOrderId != null,
  });
  const order = query.data;
  const open = order?.status !== 'PickedUp' && order?.status !== 'Cancelled';
  const manage = can('sales.preorders.manage') && !!order?.canWrite && open;
  const [pickUpOpen, setPickUpOpen] = useState(false);
  const [cancelOpen, setCancelOpen] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => setError(null), [preOrderId]);

  const show = (o: PreOrderDto) => {
    qc.setQueryData(['preorder', o.id], o);
    void qc.invalidateQueries({ queryKey: ['preorders'] });
    void qc.invalidateQueries({ queryKey: ['preorder-products'] });
  };
  const change = useMutation({
    mutationFn: (fn: () => Promise<PreOrderDto>) => fn(),
    onMutate: () => setError(null),
    onSuccess: show,
    onError: (e) => setError((e as Error).message),
  });

  return (
    <Drawer anchor="right" open={preOrderId != null} onClose={onClose} PaperProps={{ sx: { width: { xs: '100%', sm: 560 } } }}>
      <Box sx={{ p: 2 }}>
        <Stack direction="row" alignItems="center" spacing={1} sx={{ mb: 1 }}>
          <Typography variant="h6" sx={{ flexGrow: 1 }}>
            {t('preorders.drawer.title', { id: preOrderId })}
          </Typography>
          {order && <PreOrderStatusChip status={order.status} />}
          <IconButton onClick={onClose} aria-label={t('common.actions.close')}>
            <CloseIcon />
          </IconButton>
        </Stack>
        {query.isLoading && <CircularProgress />}
        {query.error && <Alert severity="error">{(query.error as Error).message}</Alert>}
        {order && (
          <Stack spacing={2}>
            <Box>
              <Typography fontWeight={600}>{order.customerName}</Typography>
              <Typography variant="body2" color="text.secondary">
                {[order.customerPhone, order.customerEmail].filter(Boolean).join(' · ')}
              </Typography>
              <Typography variant="body2" color="text.secondary">
                {t('preorders.drawer.booked', { when: fmt.dateTime(order.bookedAt) })} · {order.siteName}
              </Typography>
              {order.status === 'PickedUp' && order.completedAt && (
                <Typography variant="body2">{t('preorders.drawer.pickedUp', { when: fmt.dateTime(order.completedAt) })}</Typography>
              )}
              {order.status === 'Cancelled' && order.completedAt && (
                <Typography variant="body2">{t('preorders.drawer.cancelled', { when: fmt.dateTime(order.completedAt) })}</Typography>
              )}
            </Box>
            {!order.canWrite && <Alert severity="info">{t('preorders.drawer.readOnly')}</Alert>}
            {error && (
              <Alert severity="error" onClose={() => setError(null)}>
                {error}
              </Alert>
            )}

            <Box>
              <Typography variant="subtitle2" gutterBottom>
                {t('preorders.drawer.items')}
              </Typography>
              <Stack spacing={1.5} divider={<Divider flexItem />}>
                {order.items.map((item) => (
                  <ItemRow
                    key={item.productId}
                    item={item}
                    open={open}
                    manage={manage}
                    busy={change.isPending}
                    onSave={(quantity, price) => change.mutate(() => api.preOrderSetItem(order.id, item.productId, quantity, price))}
                  />
                ))}
              </Stack>
              {manage && (
                <AddProduct
                  busy={change.isPending}
                  onAdd={(p, quantity) => change.mutate(() => api.preOrderSetItem(order.id, p.id, quantity, null))}
                />
              )}
            </Box>

            <Box>
              <Line label={t('preorders.drawer.subtotal')} value={fmt.money(order.subtotal)} />
              <Line
                label={open ? t('preorders.drawer.taxEstimate', { label: order.taxLabel }) : t('preorders.drawer.tax', { label: order.taxLabel })}
                value={fmt.money(order.tax)}
              />
              {order.taxExempt && (
                <Typography variant="caption" color="text.secondary">
                  {t('preorders.drawer.taxExempt')}
                </Typography>
              )}
              <Line label={t('preorders.drawer.total')} value={fmt.money(order.total)} strong />
              <Line label={t('preorders.drawer.paid')} value={fmt.money(order.paid)} />
            </Box>

            <Box>
              <Typography variant="subtitle2" gutterBottom>
                {t('preorders.drawer.payments')}
              </Typography>
              {order.payments.length === 0 ? (
                <Typography variant="body2" color="text.secondary">
                  {t('preorders.drawer.noPayments')}
                </Typography>
              ) : (
                order.payments.map((p) => (
                  <Stack key={p.id} direction="row" alignItems="center" spacing={1}>
                    <Typography variant="body2" sx={{ flexGrow: 1 }}>
                      {t(`counter.tenders.${p.tender}`)}
                      {p.reference ? ` · ${p.reference}` : ''}
                      <Typography component="span" variant="caption" color="text.secondary">
                        {' · '}
                        {fmt.dateTime(p.createdAt)}
                        {p.createdByName ? ` · ${p.createdByName}` : ''}
                      </Typography>
                    </Typography>
                    <Typography variant="body2" color={p.amount < 0 ? 'error' : undefined}>
                      {fmt.money(p.amount)}
                    </Typography>
                    {manage && p.amount > 0 && p.returnId == null && (
                      <Tooltip title={t('preorders.drawer.removePayment')}>
                        <IconButton
                          size="small"
                          disabled={change.isPending}
                          onClick={() => change.mutate(() => api.preOrderPaymentRemove(order.id, p.id))}
                        >
                          <DeleteIcon fontSize="small" />
                        </IconButton>
                      </Tooltip>
                    )}
                  </Stack>
                ))
              )}
              {manage && order.depositLeft > 0 && (
                <TakeDeposit
                  max={order.depositLeft}
                  busy={change.isPending}
                  onTake={(tender, amount, reference) =>
                    change.mutate(() => api.preOrderPaymentAdd(order.id, { tender, amount, reference }))
                  }
                />
              )}
            </Box>

            {manage && order.pickUp && (
              <FormControlLabel
                control={
                  <Checkbox
                    checked={!!order.customerToldAt}
                    disabled={change.isPending}
                    onChange={(e) => change.mutate(() => api.preOrderUpdate(order.id, { told: e.target.checked }))}
                  />
                }
                label={
                  order.customerToldAt
                    ? `${t('preorders.drawer.told')} · ${t('preorders.drawer.toldAt', { when: fmt.dateTime(order.customerToldAt) })}`
                    : t('preorders.drawer.told')
                }
              />
            )}

            <TextField
              size="small"
              label={t('preorders.drawer.notes')}
              key={`notes-${order.id}-${order.notes ?? ''}`}
              defaultValue={order.notes ?? ''}
              disabled={!manage}
              multiline
              minRows={2}
              slotProps={{ htmlInput: { maxLength: 1000 } }}
              onBlur={(e) => {
                if ((e.target.value.trim() || null) !== (order.notes ?? null))
                  change.mutate(() => api.preOrderUpdate(order.id, { notes: e.target.value }));
              }}
            />

            {open && order.canWrite && (
              <Stack direction="row" spacing={1} justifyContent="space-between">
                {can('sales.counter.sell') && (
                  <Button variant="contained" disabled={!order.pickUp || change.isPending} onClick={() => setPickUpOpen(true)}>
                    {t('preorders.drawer.pickUp')}
                  </Button>
                )}
                {can('sales.preorders.manage') && (
                  <Button color="error" disabled={change.isPending} onClick={() => setCancelOpen(true)}>
                    {t('preorders.drawer.cancel')}
                  </Button>
                )}
              </Stack>
            )}
          </Stack>
        )}
      </Box>

      <PickUpDialog
        preOrderId={pickUpOpen ? (order?.id ?? null) : null}
        onClose={() => setPickUpOpen(false)}
        onDone={(result) => {
          setPickUpOpen(false);
          void qc.invalidateQueries({ queryKey: ['preorder', order?.id] });
          onPickedUp?.(result);
        }}
      />
      {order && (
        <CancelDialog
          order={order}
          open={cancelOpen}
          onClose={() => setCancelOpen(false)}
          onCancelled={(o) => {
            setCancelOpen(false);
            show(o);
          }}
        />
      )}
    </Drawer>
  );
}

function Line({ label, value, strong }: { label: string; value: string; strong?: boolean }) {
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

function ItemRow({
  item,
  open,
  manage,
  busy,
  onSave,
}: {
  item: PreOrderItemDto;
  open: boolean;
  manage: boolean;
  busy: boolean;
  onSave: (quantity: number, price: number | null) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { can } = usePermissions();
  const gameName = useGameName();
  const [quantity, setQuantity] = useState(String(item.quantity));
  const [price, setPrice] = useState(String(item.unitPrice));
  useEffect(() => {
    setQuantity(String(item.quantity));
    setPrice(String(item.unitPrice));
  }, [item.quantity, item.unitPrice]);
  const q = Math.max(0, Math.floor(Number(quantity) || 0));
  const p = cents(Number(price) || 0);
  const changed = q !== item.quantity || p !== item.unitPrice;

  return (
    <Box>
      <Stack direction="row" spacing={1} alignItems="flex-start">
        <Box sx={{ flexGrow: 1, minWidth: 0 }}>
          <Typography variant="body2" fontWeight={500}>
            {item.name}
          </Typography>
          <Typography variant="caption" color="text.secondary">
            {[gameName(item.game), item.setCode, t('preorders.drawer.each', { amount: fmt.money(item.unitPrice) })].filter(Boolean).join(' · ')}
          </Typography>
        </Box>
        <Typography variant="body2">×{fmt.number(item.quantity)}</Typography>
      </Stack>
      {item.places.map((place) => (
        <Typography key={place.lotId} variant="body2" color="success.main">
          {t('preorders.drawer.setAsideAt', {
            count: place.quantity,
            place: [place.locationName ?? t('preorders.drawer.noPlace'), place.section].filter(Boolean).join(' ▸ '),
          })}
        </Typography>
      ))}
      {open && item.waiting > 0 && (
        <Typography variant="body2" color="warning.main">
          {t('preorders.drawer.waiting', { count: item.waiting })}
          {' · '}
          {item.onOrder > 0
            ? item.expectedAt
              ? t('preorders.drawer.onOrderExpected', { count: item.onOrder, date: fmt.date(dayOnly(item.expectedAt)) })
              : t('preorders.drawer.onOrder', { count: item.onOrder })
            : t('preorders.drawer.nothingOnOrder')}
        </Typography>
      )}
      {manage && (
        <Stack direction="row" spacing={1} sx={{ mt: 1 }} alignItems="center">
          <TextField
            size="small"
            type="number"
            label={t('preorders.drawer.quantity')}
            value={quantity}
            onChange={(e) => setQuantity(e.target.value)}
            slotProps={{ htmlInput: { min: 0 } }}
            sx={{ width: 80 }}
          />
          <TextField
            size="small"
            type="number"
            label={t('preorders.drawer.price')}
            value={price}
            disabled={!can('sales.counter.price') && item.unitPrice !== 0}
            onChange={(e) => setPrice(e.target.value)}
            slotProps={{
              htmlInput: { min: 0, step: 0.01 },
              input: { startAdornment: <InputAdornment position="start">$</InputAdornment> },
            }}
            sx={{ width: 130 }}
          />
          <Button size="small" disabled={!changed || busy} onClick={() => onSave(q, p !== item.unitPrice ? p : null)}>
            {t('preorders.drawer.saveItem')}
          </Button>
          <Button size="small" color="error" disabled={busy} onClick={() => onSave(0, null)}>
            {t('preorders.drawer.removeItem')}
          </Button>
        </Stack>
      )}
    </Box>
  );
}

function AddProduct({ busy, onAdd }: { busy: boolean; onAdd: (product: PreOrderableProductDto, quantity: number) => void }) {
  const { t } = useTranslation();
  const [product, setProduct] = useState<PreOrderableProductDto | null>(null);
  const [quantity, setQuantity] = useState(1);
  return (
    <Stack direction="row" spacing={1} sx={{ mt: 2 }} alignItems="flex-start">
      <PreOrderProductPicker value={product} onChange={setProduct} disabled={busy} />
      <TextField
        size="small"
        type="number"
        label={t('preorders.drawer.quantity')}
        value={quantity}
        onChange={(e) => setQuantity(Math.max(1, Math.floor(Number(e.target.value) || 1)))}
        slotProps={{ htmlInput: { min: 1 } }}
        sx={{ width: 80 }}
      />
      <Button
        disabled={!product || busy}
        onClick={() => {
          if (!product) return;
          onAdd(product, quantity);
          setProduct(null);
          setQuantity(1);
        }}
      >
        {t('preorders.drawer.addProduct')}
      </Button>
    </Stack>
  );
}

function TakeDeposit({
  max,
  busy,
  onTake,
}: {
  max: number;
  busy: boolean;
  onTake: (tender: PaymentTender, amount: number, reference: string | null) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [tender, setTender] = useState<PaymentTender>('Cash');
  const [amount, setAmount] = useState('');
  const [reference, setReference] = useState('');
  const value = cents(Number(amount) || 0);
  return (
    <Stack spacing={1} sx={{ mt: 1.5 }}>
      <Stack direction="row" spacing={1} alignItems="flex-start">
        <SelectField
          size="small"
          label={t('preorders.drawer.tender')}
          value={tender}
          onChange={(e) => setTender(e.target.value as PaymentTender)}
          sx={{ minWidth: 140 }}
        >
          {DEPOSIT_TENDERS.map((x) => (
            <MenuItem key={x} value={x}>
              {t(`counter.tenders.${x}`)}
            </MenuItem>
          ))}
        </SelectField>
        <TextField
          size="small"
          type="number"
          label={t('preorders.drawer.amount')}
          value={amount}
          error={value > max}
          onChange={(e) => setAmount(e.target.value)}
          slotProps={{
            htmlInput: { min: 0, step: 0.01 },
            input: { startAdornment: <InputAdornment position="start">$</InputAdornment> },
          }}
          sx={{ width: 130 }}
        />
        {(tender === 'Card' || tender === 'GiftCard' || tender === 'Other') && (
          <TextField
            size="small"
            label={tender === 'GiftCard' ? t('counter.pay.giftCardNumber') : t('preorders.drawer.reference')}
            value={reference}
            onChange={(e) => setReference(e.target.value)}
            slotProps={{ htmlInput: { maxLength: 100 } }}
            sx={{ flex: 1 }}
          />
        )}
      </Stack>
      <Stack direction="row" spacing={1} alignItems="center">
        <Button
          variant="outlined"
          size="small"
          disabled={busy || value <= 0 || value > max}
          onClick={() => {
            onTake(tender, value, reference.trim() || null);
            setAmount('');
            setReference('');
          }}
        >
          {t('preorders.drawer.takeDeposit')}
        </Button>
        <Typography variant="caption" color="text.secondary">
          {t('preorders.drawer.depositLeft', { amount: fmt.money(max) })}
        </Typography>
      </Stack>
    </Stack>
  );
}

function CancelDialog({
  order,
  open,
  onClose,
  onCancelled,
}: {
  order: PreOrderDto;
  open: boolean;
  onClose: () => void;
  onCancelled: (o: PreOrderDto) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { canOrAsk } = useCanOrAsk();
  const withApproval = useManagerApproval();
  const canRefund = canOrAsk('sales.counter.refund');
  const paid = Math.max(0, order.paid);
  const [refund, setRefund] = useState('');
  const [tender, setTender] = useState<PaymentTender>('Cash');
  const [reference, setReference] = useState('');
  const [reason, setReason] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    if (!open) return;
    setRefund(canRefund && paid > 0 ? String(paid) : '0');
    setTender('Cash');
    setReference('');
    setReason('');
    setError(null);
  }, [open, paid, canRefund]);
  const amount = cents(Number(refund) || 0);
  const valid = amount >= 0 && amount <= paid && (amount === 0 || canRefund);

  const cancel = async () => {
    setBusy(true);
    setError(null);
    try {
      onCancelled(
        await withApproval(() =>
          api.preOrderCancel(order.id, { refund: amount, tender, reference: reference.trim() || null, reason: reason.trim() || null }),
        ),
      );
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };

  return (
    <Dialog open={open} onClose={busy ? undefined : onClose} fullWidth maxWidth="xs">
      <DialogTitle>{t('preorders.cancelDialog.title', { id: order.id })}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          {paid > 0 && (
            <>
              <Typography variant="body2">{t('preorders.cancelDialog.paid', { amount: fmt.money(paid) })}</Typography>
              {!canRefund && <Alert severity="info">{t('preorders.cancelDialog.noRight')}</Alert>}
              <Stack direction="row" spacing={1}>
                <TextField
                  size="small"
                  type="number"
                  label={t('preorders.cancelDialog.refund')}
                  value={refund}
                  disabled={!canRefund}
                  error={!valid}
                  onChange={(e) => setRefund(e.target.value)}
                  slotProps={{
                    htmlInput: { min: 0, max: paid, step: 0.01 },
                    input: { startAdornment: <InputAdornment position="start">$</InputAdornment> },
                  }}
                  sx={{ width: 140 }}
                />
                <SelectField
                  size="small"
                  label={t('preorders.cancelDialog.tender')}
                  value={tender}
                  disabled={!canRefund || amount === 0}
                  onChange={(e) => setTender(e.target.value as PaymentTender)}
                  sx={{ minWidth: 140 }}
                >
                  {(['Cash', 'Card', 'Check', 'StoreCredit', 'Other'] as PaymentTender[]).map((x) => (
                    <MenuItem key={x} value={x}>
                      {t(`counter.tenders.${x}`)}
                    </MenuItem>
                  ))}
                </SelectField>
              </Stack>
              {(tender === 'Card' || tender === 'Other') && amount > 0 && (
                <TextField
                  size="small"
                  label={t('preorders.cancelDialog.reference')}
                  value={reference}
                  onChange={(e) => setReference(e.target.value)}
                  slotProps={{ htmlInput: { maxLength: 100 } }}
                />
              )}
              {paid - amount > 0 && (
                <Typography variant="body2" color="text.secondary">
                  {t('preorders.cancelDialog.kept', { amount: fmt.money(cents(paid - amount)) })}
                </Typography>
              )}
            </>
          )}
          <TextField
            size="small"
            label={t('preorders.cancelDialog.reason')}
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            slotProps={{ htmlInput: { maxLength: 200 } }}
          />
          {error && <Alert severity="error">{error}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={busy}>
          {t('preorders.cancelDialog.keep')}
        </Button>
        <Button color="error" variant="contained" disabled={!valid || busy} onClick={() => void cancel()}>
          {t('preorders.cancelDialog.confirm')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
