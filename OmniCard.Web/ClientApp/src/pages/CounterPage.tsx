import { useEffect, useRef, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useQuery, useQueryClient } from '@tanstack/react-query';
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
import { api } from '../api/client';
import type { CounterCompleteResultDto, CounterStockDto, PreOrderPickUpResultDto } from '../api/types';
import { useFormatters } from '../i18n/format';
import { usePermissions } from '../context/usePermissions';
import { CounterStockSearch } from '../components/counter/CounterStockSearch';
import { CounterCart } from '../components/counter/CounterCart';
import { PayDialog } from '../components/counter/PayDialog';
import { EarnedPoints, cartDue } from '../components/rewards/CartRewards';
import { GiftCardLookupDialog, SellGiftCardDialog } from '../components/counter/GiftCardDialogs';
import { ReturnDialog } from '../components/dialogs/OrderReturns';
import { RegisterBar } from '../components/counter/RegisterBar';
import { PickUpDialog } from '../components/preorders/PickUpDialog';
import { PreOrderStatusChip } from '../components/preorders/PreOrderParts';
import { useCanOrAsk } from '../components/staff/ManagerApproval';
import { useCounterSale } from '../components/counter/useCounterSale';
import { RegisterSetupButton } from '../components/staff/RegisterSetup';

/**
 * Sales ▸ Counter — ring up a sale in the store: find or scan what the customer brings to the till, adjust
 * the cart, take payment (split across cash, card, store credit, gift cards…) and print the receipt.
 * A cart is a draft order that holds its copies, so they can't be sold twice while the customer pays.
 * The touch Register (/register) works on the same carts (see useCounterSale).
 */
export function CounterPage() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { can } = usePermissions();
  const sale = useCounterSale();
  const {
    site,
    siteName,
    multiSite,
    canWriteSite,
    cartId,
    setCartId,
    cart,
    walkInId,
    parked,
    error,
    setError,
    done,
    setDone,
    change,
    withApproval,
    ensureCart,
    leaveCart,
  } = sale;
  const { canOrAsk, atRegister } = useCanOrAsk();
  // On a register a manager can approve what the cashier may not do alone, so those stay open there.
  const rights = { canDiscount: canOrAsk('sales.counter.discount'), canPrice: canOrAsk('sales.counter.price') };

  const [focusKey, setFocusKey] = useState(0);
  const [payOpen, setPayOpen] = useState(false);
  const [sellGiftOpen, setSellGiftOpen] = useState(false);
  const [lookupGiftOpen, setLookupGiftOpen] = useState(false);
  const [parkedOpen, setParkedOpen] = useState(false);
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

  const add = async (stock: CounterStockDto) => {
    await sale.addLot(stock.lotId, 1);
    setFocusKey((k) => k + 1);
  };
  const { onLine, onRemove, onCart, onCustomer } = sale;

  const newSale = () => {
    sale.newSale();
    setFocusKey((k) => k + 1);
  };
  const discard = () => {
    if (cartId == null || !confirm(t('counter.discardConfirm'))) return;
    sale.discard(() => setFocusKey((k) => k + 1));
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
    sale.onPaid(result);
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

  const current = sale.current;
  const busy = sale.busy;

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
          <EarnedPoints result={done} />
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
                  onPoints={sale.onPoints}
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
                  {t('counter.pay.button', { amount: fmt.money(cartDue(current)) })}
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
          amount={cartDue(current)}
          walkIn={current.walkIn}
          customerCredit={current.customerCredit}
          open={payOpen}
          onClose={() => setPayOpen(false)}
          onSubmit={async (payments) =>
            onPaid(
              await withApproval(() => api.counterComplete(current.id, current.total, payments, current.rewards?.redeemCredit)),
            )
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
            pointsEarned: result.pointsEarned,
            pointsBalance: result.pointsBalance,
            newLevel: result.newLevel,
          });
          setPickedUp(result);
          sale.afterSale();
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
                  sale.resume(d.id);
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
