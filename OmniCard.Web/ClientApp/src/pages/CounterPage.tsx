import { useEffect, useRef, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Badge,
  Box,
  Button,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  List,
  ListItemButton,
  ListItemText,
  Paper,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import CardGiftcardIcon from '@mui/icons-material/CardGiftcard';
import AddIcon from '@mui/icons-material/Add';
import PauseCircleOutlineIcon from '@mui/icons-material/PauseCircleOutline';
import PaymentsIcon from '@mui/icons-material/Payments';
import ReceiptLongIcon from '@mui/icons-material/ReceiptLong';
import SearchIcon from '@mui/icons-material/Search';
import EventAvailableIcon from '@mui/icons-material/EventAvailable';
import { useTranslation } from 'react-i18next';
import { api, ApiError } from '../api/client';
import type {
  CounterCartDto,
  CounterCartUpdateRequest,
  CounterCompleteResultDto,
  CounterDraftDto,
  CounterLineUpdateRequest,
  CounterStockDto,
  PreOrderPickUpResultDto,
} from '../api/types';
import { useFormatters } from '../i18n/format';
import { usePermissions } from '../context/usePermissions';
import { useSite } from '../context/SiteContext';
import { CounterStockSearch } from '../components/counter/CounterStockSearch';
import { CounterCart } from '../components/counter/CounterCart';
import { PayDialog } from '../components/counter/PayDialog';
import { GiftCardLookupDialog, SellGiftCardDialog } from '../components/counter/GiftCardDialogs';
import { ReturnDialog } from '../components/dialogs/OrderReturns';
import { RegisterBar } from '../components/counter/RegisterBar';
import { PickUpDialog } from '../components/preorders/PickUpDialog';
import { PreOrderStatusChip } from '../components/preorders/PreOrderParts';
import { useCanOrAsk, useManagerApproval } from '../components/staff/ManagerApproval';
import { RegisterSetupButton } from '../components/staff/RegisterSetup';

/** The cart this browser is working on, per site (a per-browser convenience: carts themselves are on the server). */
const cartKey = (siteId: number) => `omnicard.counter.cart.${siteId}`;
const WALK_IN_KEY = 'omnicard.counter.walkIn';

function readNumber(key: string): number | null {
  try {
    const v = Number(localStorage.getItem(key));
    return Number.isInteger(v) && v > 0 ? v : null;
  } catch {
    return null;
  }
}
function writeNumber(key: string, value: number | null) {
  try {
    if (value == null) localStorage.removeItem(key);
    else localStorage.setItem(key, String(value));
  } catch {
    // Per-browser convenience only.
  }
}

/**
 * Sales ▸ Counter — ring up a sale in the store: find or scan what the customer brings to the till, adjust
 * the cart, take payment (split across cash, card, store credit, gift cards…) and print the receipt.
 * A cart is a draft order that holds its copies, so they can't be sold twice while the customer pays.
 */
export function CounterPage() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { can } = usePermissions();
  const { siteId, sites, multiSite } = useSite();
  const site = siteId ?? (multiSite ? undefined : sites.find((s) => s.isDefault)?.id);
  const siteName = multiSite ? sites.find((s) => s.id === site)?.name : undefined;
  const canWriteSite = site !== undefined && (!multiSite || sites.find((s) => s.id === site)?.access === 'Write');
  const { canOrAsk, atRegister } = useCanOrAsk();
  const withApproval = useManagerApproval();
  // On a register a manager can approve what the cashier may not do alone, so those stay open there.
  const rights = { canDiscount: canOrAsk('sales.counter.discount'), canPrice: canOrAsk('sales.counter.price') };

  const [cartId, setCartIdState] = useState<number | null>(null);
  const [walkInId, setWalkInId] = useState<number | null>(() => readNumber(WALK_IN_KEY));
  const [focusKey, setFocusKey] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const [payOpen, setPayOpen] = useState(false);
  const [sellGiftOpen, setSellGiftOpen] = useState(false);
  const [lookupGiftOpen, setLookupGiftOpen] = useState(false);
  const [parkedOpen, setParkedOpen] = useState(false);
  const [done, setDone] = useState<CounterCompleteResultDto | null>(null);
  const [returnOpen, setReturnOpen] = useState(false);
  const [returned, setReturned] = useState<{ orderId: number; isVoid: boolean } | null>(null);
  const [preOrdersOpen, setPreOrdersOpen] = useState(false);
  const [pickUpId, setPickUpId] = useState<number | null>(null);
  const [pickedUp, setPickedUp] = useState<PreOrderPickUpResultDto | null>(null);
  const preOrdersReady = useQuery({
    queryKey: ['preorders', site ?? null, 'ready'],
    queryFn: () => api.preOrders(site, 'ready'),
    enabled: site !== undefined && can('sales.counter.sell'),
  });
  const readyPreOrders = preOrdersReady.data ?? [];

  const setCartId = (id: number | null) => {
    setCartIdState(id);
    if (site !== undefined) writeNumber(cartKey(site), id);
  };
  // Pick up this browser's cart for the site (after a reload, or switching sites).
  useEffect(() => {
    setCartIdState(site !== undefined ? readNumber(cartKey(site)) : null);
  }, [site]);

  const cart = useQuery({
    queryKey: ['counter-cart', cartId],
    queryFn: () => api.counterCart(cartId!),
    enabled: cartId != null,
    retry: false,
  });
  // A cart that was sold, thrown away or purged elsewhere: start afresh.
  useEffect(() => {
    if (cart.error instanceof ApiError && (cart.error.status === 404 || cart.error.status === 409)) setCartId(null);
    else if (cart.data?.completedAt) setCartId(null);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cart.error, cart.data?.completedAt]);
  useEffect(() => {
    if (cart.data?.walkIn && cart.data.customerId !== walkInId) {
      setWalkInId(cart.data.customerId);
      writeNumber(WALK_IN_KEY, cart.data.customerId);
    }
  }, [cart.data, walkInId]);

  const drafts = useQuery({
    queryKey: ['counter-carts', site ?? null],
    queryFn: () => api.counterCarts(site),
    enabled: site !== undefined,
    refetchInterval: 30_000,
  });
  const parked = (drafts.data ?? []).filter((d) => d.id !== cartId);

  const show = (c: CounterCartDto) => {
    qc.setQueryData(['counter-cart', c.id], c);
    void qc.invalidateQueries({ queryKey: ['counter-carts'] });
  };

  /** Runs a cart change; the server answers with the whole recalculated cart. */
  const change = useMutation({
    mutationFn: (fn: () => Promise<CounterCartDto | void>) => withApproval(fn),
    onMutate: () => setError(null),
    onSuccess: (c) => {
      if (c) show(c);
      // Every change can move the parked list (a discarded or emptied cart leaves it).
      void qc.invalidateQueries({ queryKey: ['counter-carts'] });
    },
    onError: (e) => {
      setError((e as Error).message);
      if (cartId != null) void qc.invalidateQueries({ queryKey: ['counter-cart', cartId] });
    },
  });

  /** The cart to add to, made when the first thing goes in (so empty carts don't pile up). */
  const ensureCart = async (): Promise<number> => {
    if (cartId != null) return cartId;
    const created = await api.counterCartCreate(site);
    show(created);
    setCartId(created.id);
    return created.id;
  };

  const add = async (stock: CounterStockDto) => {
    await change.mutateAsync(async () => {
      const id = await ensureCart();
      return api.counterAdd(id, stock.lotId, 1);
    });
    void qc.invalidateQueries({ queryKey: ['counter-stock'] });
    setFocusKey((k) => k + 1);
  };
  const onLine = (lineId: number, body: CounterLineUpdateRequest) =>
    change.mutate(() => api.counterLineUpdate(cartId!, lineId, body));
  const onRemove = (lineId: number) => change.mutate(() => api.counterLineRemove(cartId!, lineId));
  const onCart = (body: CounterCartUpdateRequest) => change.mutate(() => api.counterCartUpdate(cartId!, body));
  const onCustomer = (customerId: number | null) =>
    change.mutate(async () => api.counterCustomer(await ensureCart(), customerId));

  /** Takes a cart off the parked list at once (the server has already thrown it away). */
  const forgetCart = (id: number) => {
    qc.removeQueries({ queryKey: ['counter-cart', id] });
    qc.setQueryData<CounterDraftDto[]>(['counter-carts', site ?? null], (old) => old?.filter((d) => d.id !== id));
  };

  /** Leaving a sale with nothing in it throws it away instead of parking an empty cart. */
  const leaveCart = () => {
    const leaving = cartId != null ? qc.getQueryData<CounterCartDto>(['counter-cart', cartId]) : undefined;
    if (leaving && leaving.lines.length === 0 && !leaving.completedAt) {
      forgetCart(leaving.id);
      void api
        .counterCartDiscard(leaving.id)
        .catch(() => undefined)
        .finally(() => void qc.invalidateQueries({ queryKey: ['counter-carts'] }));
    }
  };

  const newSale = () => {
    leaveCart();
    setCartId(null);
    setDone(null);
    setError(null);
    setFocusKey((k) => k + 1);
  };
  const discard = () => {
    if (cartId == null || !confirm(t('counter.discardConfirm'))) return;
    const id = cartId;
    change.mutate(async () => {
      await api.counterCartDiscard(id);
      forgetCart(id);
      setCartId(null);
      setDone(null);
      setFocusKey((k) => k + 1);
    });
  };

  // `/counter?customer=12` (Intake ▸ Start a sale): a new sale for that customer, parking any sale in progress.
  const [params, setParams] = useSearchParams();
  const startFor = Number(params.get('customer'));
  const started = useRef<number | null>(null);
  useEffect(() => {
    if (!Number.isInteger(startFor) || startFor <= 0 || site === undefined || !canWriteSite) return;
    if (started.current === startFor) return;
    started.current = startFor;
    leaveCart();
    setDone(null);
    change.mutate(async () => {
      const created = await api.counterCartCreate(site);
      setCartId(created.id);
      return api.counterCustomer(created.id, startFor);
    });
    const next = new URLSearchParams(params);
    next.delete('customer');
    setParams(next, { replace: true });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [startFor, site, canWriteSite]);

  const onPaid = (result: CounterCompleteResultDto) => {
    setPayOpen(false);
    setDone(result);
    if (cartId != null) qc.removeQueries({ queryKey: ['counter-cart', cartId] });
    setCartId(null);
    void qc.invalidateQueries({ queryKey: ['counter-carts'] });
    void qc.invalidateQueries({ queryKey: ['counter-stock'] });
    void qc.invalidateQueries({ queryKey: ['customers'] });
    void qc.invalidateQueries({ queryKey: ['orders'] });
    void qc.invalidateQueries({ queryKey: ['dashboard'] });
    void qc.invalidateQueries({ queryKey: ['register-shift'] });
  };

  if (multiSite && site === undefined) {
    return (
      <Stack spacing={2}>
        <Typography variant="h4">{t('counter.title')}</Typography>
        <Alert severity="info">{t('counter.pickSite')}</Alert>
      </Stack>
    );
  }
  if (site === undefined) return <CircularProgress />;

  const current = cartId != null ? cart.data : undefined;
  const busy = change.isPending;

  return (
    <Stack spacing={2}>
      <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
        <Typography variant="h4" sx={{ flexGrow: 1 }}>
          {siteName ? t('counter.titleAtSite', { site: siteName }) : t('counter.title')}
        </Typography>
        <Button startIcon={<SearchIcon />} onClick={() => setLookupGiftOpen(true)}>
          {t('counter.giftCards.lookup')}
        </Button>
        <Button
          startIcon={
            <Badge badgeContent={parked.length} color="secondary">
              <PauseCircleOutlineIcon />
            </Badge>
          }
          disabled={parked.length === 0}
          onClick={() => setParkedOpen(true)}
        >
          {t('counter.parked.button')}
        </Button>
        {can('sales.counter.sell') && (
          <Button
            startIcon={
              <Badge badgeContent={readyPreOrders.length} color="secondary">
                <EventAvailableIcon />
              </Badge>
            }
            onClick={() => setPreOrdersOpen(true)}
          >
            {t('preorders.counter.button')}
          </Button>
        )}
        <Button variant="outlined" startIcon={<AddIcon />} onClick={newSale} disabled={cartId == null && !done}>
          {t('counter.newSale')}
        </Button>
        <RegisterSetupButton siteId={site} atRegister={atRegister} />
      </Stack>

      {!canWriteSite && <Alert severity="warning">{t('counter.readOnlySite')}</Alert>}
      <RegisterBar siteId={site} canWriteSite={canWriteSite} />

      {done && (
        <Alert
          severity="success"
          action={
            <Stack direction="row" spacing={1}>
              <Button
                color="inherit"
                startIcon={<ReceiptLongIcon />}
                component="a"
                href={api.receiptHtmlUrl(done.orderId)}
                target="_blank"
                rel="noopener"
              >
                {t('counter.done.receipt')}
              </Button>
              {canOrAsk('sales.counter.refund') && (
                <Button color="inherit" onClick={() => setReturnOpen(true)}>
                  {t('counter.done.returnOrVoid')}
                </Button>
              )}
              <Button color="inherit" onClick={() => setDone(null)}>
                {t('common.actions.close')}
              </Button>
            </Stack>
          }
        >
          <Typography fontWeight={600}>
            {done.change > 0
              ? t('counter.done.change', { amount: fmt.money(done.change) })
              : t('counter.done.paid', { amount: fmt.money(done.total) })}
          </Typography>
          <Typography variant="body2">
            {t('counter.done.sale', { id: done.orderId })}
            {done.customerCredit != null && ` · ${t('counter.done.creditLeft', { amount: fmt.money(done.customerCredit) })}`}
          </Typography>
        </Alert>
      )}

      {done && pickedUp && done.orderId === pickedUp.orderId && (pickedUp.restOrderId != null || pickedUp.givenBack > 0) && (
        <Alert severity="info" onClose={() => setPickedUp(null)}>
          {[
            t('preorders.pickUp.done', { id: pickedUp.orderId }),
            pickedUp.restOrderId != null ? t('preorders.pickUp.rest', { id: pickedUp.restOrderId }) : null,
            pickedUp.givenBack > 0 ? t('preorders.pickUp.givenBack', { amount: fmt.money(pickedUp.givenBack) }) : null,
          ]
            .filter(Boolean)
            .join(' ')}
        </Alert>
      )}

      {returned && (
        <Alert severity="info" onClose={() => setReturned(null)}>
          {returned.isVoid
            ? t('counter.done.voided', { id: returned.orderId })
            : t('counter.done.returned', { id: returned.orderId })}
        </Alert>
      )}
      {done && (
        <ReturnDialog
          open={returnOpen}
          orderId={done.orderId}
          onClose={() => setReturnOpen(false)}
          onDone={(ret) => {
            setReturnOpen(false);
            setReturned({ orderId: done.orderId, isVoid: ret.isVoid });
            setDone(null);
            window.open(api.orderReturnReceiptUrl(done.orderId, ret.id), '_blank', 'noopener');
          }}
        />
      )}

      <Box
        sx={{
          display: 'grid',
          gap: 2,
          gridTemplateColumns: { xs: '1fr', lg: 'minmax(0, 1fr) 440px' },
          alignItems: 'start',
        }}
      >
        <Stack spacing={1.5}>
          <CounterStockSearch siteId={site} onAdd={add} busy={busy || !canWriteSite} focusKey={focusKey} />
          <Box>
            <Button startIcon={<CardGiftcardIcon />} onClick={() => setSellGiftOpen(true)} disabled={!canWriteSite}>
              {t('counter.giftCards.sell')}
            </Button>
          </Box>
        </Stack>

        <Paper variant="outlined" sx={{ p: 2, position: { lg: 'sticky' }, top: { lg: 80 } }}>
          <Stack spacing={1.5}>
            <Stack direction="row" alignItems="center" spacing={1}>
              <Typography variant="h6" sx={{ flexGrow: 1 }}>
                {current ? t('counter.cart.title', { id: current.id }) : t('counter.cart.newTitle')}
              </Typography>
              {busy && <CircularProgress size={18} />}
            </Stack>
            {error && (
              <Alert severity="error" onClose={() => setError(null)}>
                {error}
              </Alert>
            )}
            {cartId != null && cart.isLoading && <CircularProgress />}
            {current ? (
              <>
                <CounterCart
                  cart={current}
                  rights={rights}
                  busy={busy}
                  walkInId={walkInId}
                  onLine={onLine}
                  onRemove={onRemove}
                  onCart={onCart}
                  onCustomer={onCustomer}
                />
                <TextField
                  size="small"
                  label={t('counter.cart.note')}
                  helperText={t('counter.cart.noteHint')}
                  defaultValue={current.note ?? ''}
                  key={`note-${current.id}`}
                  onBlur={(e) => {
                    if ((e.target.value.trim() || null) !== (current.note ?? null)) onCart({ note: e.target.value });
                  }}
                  slotProps={{ htmlInput: { maxLength: 200 } }}
                />
                <Button
                  variant="contained"
                  size="large"
                  startIcon={<PaymentsIcon />}
                  disabled={busy || current.lines.length === 0}
                  onClick={() => setPayOpen(true)}
                >
                  {t('counter.pay.button', { amount: fmt.money(current.total) })}
                </Button>
                <Stack direction="row" justifyContent="space-between">
                  <Button onClick={newSale} disabled={busy || current.lines.length === 0}>
                    {t('counter.park')}
                  </Button>
                  <Button color="error" onClick={discard} disabled={busy}>
                    {t('counter.discard')}
                  </Button>
                </Stack>
              </>
            ) : (
              cartId == null && (
                <Typography variant="body2" color="text.secondary" sx={{ py: 3, textAlign: 'center' }}>
                  {t('counter.cart.startHint')}
                </Typography>
              )
            )}
          </Stack>
        </Paper>
      </Box>

      {current && (
        <PayDialog
          amount={current.total}
          walkIn={current.walkIn}
          customerCredit={current.customerCredit}
          open={payOpen}
          onClose={() => setPayOpen(false)}
          onSubmit={async (payments) =>
            onPaid(await withApproval(() => api.counterComplete(current.id, current.total, payments)))
          }
          onStale={() => void qc.invalidateQueries({ queryKey: ['counter-cart', current.id] })}
        />
      )}
      <SellGiftCardDialog
        open={sellGiftOpen}
        onClose={() => setSellGiftOpen(false)}
        onSell={async (code, amount) => {
          await change.mutateAsync(async () => api.counterGiftCardAdd(await ensureCart(), code, amount));
        }}
      />
      <GiftCardLookupDialog open={lookupGiftOpen} onClose={() => setLookupGiftOpen(false)} />

      <Dialog open={preOrdersOpen} onClose={() => setPreOrdersOpen(false)} fullWidth maxWidth="sm">
        <DialogTitle>{t('preorders.counter.title')}</DialogTitle>
        <DialogContent>
          {preOrdersReady.isLoading ? (
            <CircularProgress />
          ) : readyPreOrders.length === 0 ? (
            <Typography color="text.secondary">{t('preorders.counter.empty')}</Typography>
          ) : (
            <List dense>
              {readyPreOrders.map((p) => (
                <ListItemButton
                  key={p.id}
                  disabled={!canWriteSite}
                  onClick={() => {
                    setPreOrdersOpen(false);
                    setPickUpId(p.id);
                  }}
                >
                  <ListItemText
                    primary={`#${p.id} · ${p.customerName}${p.customerPhone ? ` · ${p.customerPhone}` : ''}`}
                    secondary={t('preorders.counter.line', {
                      items: p.items,
                      setAside: fmt.number(p.setAside),
                      quantity: fmt.number(p.quantity),
                      paid: fmt.money(p.paid),
                    })}
                  />
                  <PreOrderStatusChip status={p.status} />
                </ListItemButton>
              ))}
            </List>
          )}
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setPreOrdersOpen(false)}>{t('common.actions.close')}</Button>
        </DialogActions>
      </Dialog>
      <PickUpDialog
        preOrderId={pickUpId}
        onClose={() => setPickUpId(null)}
        onDone={(result) => {
          setPickUpId(null);
          setError(null);
          setReturned(null);
          setDone({
            orderId: result.orderId,
            total: result.total,
            paid: result.paid,
            change: result.change,
            customerCredit: result.customerCredit,
          });
          setPickedUp(result);
          void qc.invalidateQueries({ queryKey: ['counter-stock'] });
          void qc.invalidateQueries({ queryKey: ['customers'] });
          void qc.invalidateQueries({ queryKey: ['orders'] });
          void qc.invalidateQueries({ queryKey: ['dashboard'] });
          void qc.invalidateQueries({ queryKey: ['register-shift'] });
        }}
      />
      <Dialog open={parkedOpen} onClose={() => setParkedOpen(false)} fullWidth maxWidth="xs">
        <DialogTitle>{t('counter.parked.title')}</DialogTitle>
        <DialogContent>
          <List dense>
            {parked.map((d) => (
              <ListItemButton
                key={d.id}
                onClick={() => {
                  setParkedOpen(false);
                  setDone(null);
                  setError(null);
                  leaveCart();
                  setCartId(d.id);
                }}
              >
                <ListItemText
                  primary={`${d.note || (d.walkIn ? t('counter.cart.walkIn') : d.customerName)} · ${fmt.money(d.total)}`}
                  secondary={t('counter.parked.line', {
                    items: d.items,
                    when: fmt.dateTime(d.createdAt),
                    cashier: d.cashierName || '—',
                  })}
                />
              </ListItemButton>
            ))}
          </List>
          <Typography variant="caption" color="text.secondary">
            {t('counter.parked.hint')}
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setParkedOpen(false)}>{t('common.actions.close')}</Button>
        </DialogActions>
      </Dialog>
    </Stack>
  );
}
