import { useRef, useState } from 'react';
import { Link as RouterLink } from 'react-router-dom';
import { useQueryClient } from '@tanstack/react-query';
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
  Typography,
} from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import CardGiftcardIcon from '@mui/icons-material/CardGiftcard';
import PauseCircleOutlineIcon from '@mui/icons-material/PauseCircleOutline';
import QrCodeScannerIcon from '@mui/icons-material/QrCodeScanner';
import ReceiptLongIcon from '@mui/icons-material/ReceiptLong';
import SearchIcon from '@mui/icons-material/Search';
import ShoppingCartCheckoutIcon from '@mui/icons-material/ShoppingCartCheckout';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type { CounterAdHocRequest, CounterCartDto, CounterStockDto } from '../api/types';
import { useFormatters } from '../i18n/format';
import { useBarcodeWedge } from '../lib/barcodeWedge';
import { useCounterSale } from '../components/counter/useCounterSale';
import { CounterStockSearch } from '../components/counter/CounterStockSearch';
import { PayDialog } from '../components/counter/PayDialog';
import { EarnedPoints, cartDue } from '../components/rewards/CartRewards';
import { RegisterBar } from '../components/counter/RegisterBar';
import { SellGiftCardDialog } from '../components/counter/GiftCardDialogs';
import { ReturnDialog } from '../components/dialogs/OrderReturns';
import { useCanOrAsk } from '../components/staff/ManagerApproval';
import { RegisterSetupButton } from '../components/staff/RegisterSetup';
import { RegisterTicket, type TicketHighlight } from '../components/register/RegisterTicket';
import { AdHocPanel, type AdHocPrefill } from '../components/register/AdHocPanel';
import { RegisterSummary } from '../components/register/RegisterSummary';
import { touchSx } from '../components/register/TouchKeypad';

/** A short tone: high when a scan went in, low when it didn't. Best effort (no sound where audio is blocked). */
let audio: AudioContext | null = null;
function beep(ok: boolean) {
  try {
    audio ??= new AudioContext();
    const osc = audio.createOscillator();
    const gain = audio.createGain();
    osc.frequency.value = ok ? 1320 : 220;
    gain.gain.value = 0.08;
    osc.connect(gain).connect(audio.destination);
    osc.start();
    osc.stop(audio.currentTime + (ok ? 0.08 : 0.25));
  } catch {
    // No sound is fine.
  }
}

/** What happened to the last scan that didn't go in, shown without blocking the ticket. */
type ScanNotice = { kind: 'notFound' | 'allTaken' | 'error'; code: string; text: string } | null;

/**
 * Sales ▸ Register — the touch point-of-sale. Scanning a barcode with a USB/Bluetooth scanner puts the item on the
 * ticket with nothing to tap first; department tiles and a keypad ring up anything without a stock record; big
 * steppers and a big Pay button work with a finger. It sells through the same server carts as Sales ▸ Counter
 * (shared in this browser), so a sale can move between the two.
 */
export function RegisterPage() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const sale = useCounterSale();
  const { site, siteName, multiSite, canWriteSite, current, busy, done } = sale;
  const { canOrAsk, atRegister } = useCanOrAsk();
  const rights = { canDiscount: canOrAsk('sales.counter.discount'), canPrice: canOrAsk('sales.counter.price') };

  const [highlight, setHighlight] = useState<TicketHighlight | null>(null);
  const [notice, setNotice] = useState<ScanNotice>(null);
  const [scanning, setScanning] = useState(false);
  const [prefill, setPrefill] = useState<AdHocPrefill | null>(null);
  const [searchOpen, setSearchOpen] = useState(false);
  const [parkedOpen, setParkedOpen] = useState(false);
  const [payOpen, setPayOpen] = useState(false);
  const [giftOpen, setGiftOpen] = useState(false);
  const [returnOpen, setReturnOpen] = useState(false);
  const [returned, setReturned] = useState<{ orderId: number; isVoid: boolean } | null>(null);

  /** Flashes the line that holds `lotId` (or the newest line) in the cart the server sent back. */
  const flashLine = (cart: CounterCartDto, lotId?: number) => {
    const line = lotId != null ? cart.lines.find((l) => l.lotId === lotId) : cart.lines[cart.lines.length - 1];
    if (line) setHighlight((h) => ({ lineId: line.id, n: (h?.n ?? 0) + 1 }));
  };

  const addLot = async (lotId: number) => {
    setReturned(null);
    if (done) sale.setDone(null);
    const cart = await sale.addLot(lotId, 1);
    flashLine(cart, lotId);
  };

  // Scans are handled one at a time, in the order they came, so a fast run of scans never races.
  const queue = useRef<Promise<void>>(Promise.resolve());
  const handleScan = async (code: string) => {
    if (site === undefined || !canWriteSite) return;
    setNotice(null);
    setScanning(true);
    try {
      const result = await api.counterBarcode(code, site);
      if (result.lotId != null) {
        try {
          await addLot(result.lotId);
          beep(true);
        } catch {
          beep(false); // the ticket shows why (sale.error)
        }
      } else if (result.matches.length > 0) {
        setNotice({ kind: 'allTaken', code, text: t('register.scan.allTaken', { name: result.matches[0].name }) });
        beep(false);
      } else {
        setNotice({ kind: 'notFound', code, text: t('register.scan.notFound', { code }) });
        beep(false);
      }
    } catch (e) {
      setNotice({ kind: 'error', code, text: (e as Error).message });
      beep(false);
    } finally {
      setScanning(false);
    }
  };
  useBarcodeWedge(
    (code) => {
      queue.current = queue.current.then(() => handleScan(code));
    },
    site !== undefined && canWriteSite,
  );

  const addAdHoc = async (request: CounterAdHocRequest) => {
    setReturned(null);
    if (done) sale.setDone(null);
    const cart = (await sale.change.mutateAsync(async () =>
      api.counterAdHoc(await sale.ensureCart(), request),
    )) as CounterCartDto;
    flashLine(cart);
  };

  const fromSearch = async (stock: CounterStockDto) => {
    try {
      await addLot(stock.lotId);
      setSearchOpen(false);
    } catch {
      // The ticket shows why (sale.error).
    }
  };

  const voidTicket = () => {
    if (sale.cartId == null) return;
    if (current && current.lines.length > 0 && !confirm(t('counter.discardConfirm'))) return;
    sale.discard();
  };

  if (multiSite && site === undefined) {
    return (
      <Stack spacing={2}>
        <Typography variant="h4">{t('register.title')}</Typography>
        <Alert severity="info">{t('counter.pickSite')}</Alert>
      </Stack>
    );
  }
  if (site === undefined) return <CircularProgress />;

  const big = { minHeight: 48, ...touchSx };

  const summary =
    current ? (
      <RegisterSummary
        cart={current}
        rights={rights}
        busy={busy}
        walkInId={sale.walkInId}
        onCart={sale.onCart}
        onCustomer={sale.onCustomer}
        onPoints={sale.onPoints}
        onPay={() => setPayOpen(true)}
        onPark={() => sale.newSale()}
        onVoid={voidTicket}
      />
    ) : (
      <Stack spacing={1.5}>
        <Typography color="text.secondary">{t('register.summary.startHint')}</Typography>
        <Button variant="contained" size="large" disabled sx={{ minHeight: 80, fontSize: '1.5rem', ...touchSx }}>
          {t('counter.pay.button', { amount: fmt.money(0) })}
        </Button>
      </Stack>
    );

  return (
    <Stack spacing={1.5} sx={{ '& .MuiButtonBase-root': touchSx }}>
      <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
        <Typography variant="h4" sx={{ flexGrow: 1 }}>
          {siteName ? t('register.titleAtSite', { site: siteName }) : t('register.title')}
        </Typography>
        <Button variant="outlined" startIcon={<SearchIcon />} onClick={() => setSearchOpen(true)} disabled={!canWriteSite} sx={big}>
          {t('register.findItem')}
        </Button>
        <Button
          variant="outlined"
          startIcon={
            <Badge badgeContent={sale.parked.length} color="secondary">
              <PauseCircleOutlineIcon />
            </Badge>
          }
          disabled={sale.parked.length === 0}
          onClick={() => setParkedOpen(true)}
          sx={big}
        >
          {t('counter.parked.button')}
        </Button>
        <Button variant="outlined" startIcon={<CardGiftcardIcon />} onClick={() => setGiftOpen(true)} disabled={!canWriteSite} sx={big}>
          {t('counter.giftCards.sell')}
        </Button>
        <Button
          variant="contained"
          startIcon={<AddIcon />}
          onClick={() => sale.newSale()}
          disabled={sale.cartId == null && !done}
          sx={big}
        >
          {t('counter.newSale')}
        </Button>
        <Button component={RouterLink} to="/counter" startIcon={<ShoppingCartCheckoutIcon />} sx={big}>
          {t('register.counterView')}
        </Button>
        <RegisterSetupButton siteId={site} atRegister={atRegister} />
      </Stack>

      {!canWriteSite && <Alert severity="warning">{t('counter.readOnlySite')}</Alert>}
      <RegisterBar siteId={site} canWriteSite={canWriteSite} />

      {done && (
        <Alert
          severity="success"
          action={
            <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
              <Button
                color="inherit"
                startIcon={<ReceiptLongIcon />}
                component="a"
                href={api.receiptHtmlUrl(done.orderId)}
                target="_blank"
                rel="noopener"
                sx={big}
              >
                {t('counter.done.receipt')}
              </Button>
              {canOrAsk('sales.counter.refund') && (
                <Button color="inherit" onClick={() => setReturnOpen(true)} sx={big}>
                  {t('counter.done.returnOrVoid')}
                </Button>
              )}
              <Button color="inherit" onClick={() => sale.setDone(null)} sx={big}>
                {t('common.actions.close')}
              </Button>
            </Stack>
          }
        >
          <Typography variant="h6">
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
      {returned && (
        <Alert severity="info" onClose={() => setReturned(null)}>
          {returned.isVoid ? t('counter.done.voided', { id: returned.orderId }) : t('counter.done.returned', { id: returned.orderId })}
        </Alert>
      )}

      {notice && (
        <Alert
          severity={notice.kind === 'error' ? 'error' : 'warning'}
          onClose={() => setNotice(null)}
          action={
            notice.kind === 'notFound' ? (
              <Stack direction="row" spacing={1}>
                <Button color="inherit" onClick={() => { setNotice(null); setSearchOpen(true); }} sx={big}>
                  {t('register.scan.search')}
                </Button>
                <Button
                  color="inherit"
                  onClick={() => {
                    setNotice(null);
                    setPrefill((p) => ({ note: notice.code, n: (p?.n ?? 0) + 1 }));
                  }}
                  sx={big}
                >
                  {t('register.scan.addAdHoc')}
                </Button>
              </Stack>
            ) : undefined
          }
        >
          {notice.text}
        </Alert>
      )}

      <Box
        sx={{
          display: 'grid',
          gap: 2,
          alignItems: 'start',
          gridTemplateColumns: { xs: '1fr', md: 'minmax(0, 1fr) 360px', lg: 'minmax(0, 1.15fr) minmax(320px, 0.85fr) 380px' },
          gridTemplateAreas: {
            xs: '"ticket" "summary" "adhoc"',
            md: '"ticket summary" "adhoc summary"',
            lg: '"ticket adhoc summary"',
          },
        }}
      >
        <Paper variant="outlined" sx={{ gridArea: 'ticket', p: 1.5 }}>
          <Stack direction="row" alignItems="center" spacing={1} sx={{ mb: 1 }}>
            <Typography variant="h6" sx={{ flexGrow: 1 }}>
              {current ? t('register.ticket.titleNumbered', { id: current.id }) : t('register.ticket.title')}
            </Typography>
            {(busy || scanning) && <CircularProgress size={20} />}
            <QrCodeScannerIcon color={canWriteSite ? 'action' : 'disabled'} titleAccess={t('register.scanHint')} />
          </Stack>
          {sale.error && (
            <Alert severity="error" onClose={() => sale.setError(null)} sx={{ mb: 1 }}>
              {sale.error}
            </Alert>
          )}
          <Box sx={{ maxHeight: { md: '50vh', lg: 'calc(100vh - 260px)' }, overflowY: 'auto', pr: 0.5 }}>
            {sale.cartId != null && sale.cart.isLoading ? (
              <CircularProgress />
            ) : current ? (
              <RegisterTicket
                cart={current}
                rights={rights}
                busy={busy}
                highlight={highlight}
                onLine={sale.onLine}
                onRemove={sale.onRemove}
              />
            ) : (
              <Typography color="text.secondary" sx={{ py: 6, textAlign: 'center' }}>
                {t('register.ticket.empty')}
              </Typography>
            )}
          </Box>
          <Typography variant="caption" color="text.secondary" component="div" sx={{ mt: 1 }}>
            {t('register.scanHint')}
          </Typography>
        </Paper>

        <Paper variant="outlined" sx={{ gridArea: 'adhoc', p: 1.5 }}>
          <AdHocPanel disabled={!canWriteSite || busy} prefill={prefill} onAdd={addAdHoc} />
        </Paper>

        <Paper variant="outlined" sx={{ gridArea: 'summary', p: 1.5, position: { md: 'sticky' }, top: { md: 80 } }}>
          {summary}
        </Paper>
      </Box>

      {current && (
        <PayDialog
          amount={cartDue(current)}
          walkIn={current.walkIn}
          customerCredit={current.customerCredit}
          open={payOpen}
          onClose={() => setPayOpen(false)}
          onSubmit={async (payments) => {
            const result = await sale.withApproval(() => 
              api.counterComplete(current.id, current.total, payments, current.rewards?.redeemCredit),
            );
            setPayOpen(false);
            setReturned(null);
            setNotice(null);
            sale.onPaid(result);
          }}
          onStale={() => void qc.invalidateQueries({ queryKey: ['counter-cart', current.id] })}
        />
      )}
      {done && (
        <ReturnDialog
          open={returnOpen}
          orderId={done.orderId}
          onClose={() => setReturnOpen(false)}
          onDone={(ret) => {
            setReturnOpen(false);
            setReturned({ orderId: done.orderId, isVoid: ret.isVoid });
            sale.setDone(null);
            window.open(api.orderReturnReceiptUrl(done.orderId, ret.id), '_blank', 'noopener');
          }}
        />
      )}
      <SellGiftCardDialog
        open={giftOpen}
        onClose={() => setGiftOpen(false)}
        onSell={async (code, amount) => {
          const cart = (await sale.change.mutateAsync(async () =>
            api.counterGiftCardAdd(await sale.ensureCart(), code, amount),
          )) as CounterCartDto;
          flashLine(cart);
        }}
      />

      <Dialog open={searchOpen} onClose={() => setSearchOpen(false)} fullWidth maxWidth="md">
        <DialogTitle>{t('register.findItem')}</DialogTitle>
        <DialogContent>
          <Box sx={{ pt: 1 }}>
            {searchOpen && <CounterStockSearch siteId={site} onAdd={fromSearch} busy={busy || !canWriteSite} focusKey={0} />}
          </Box>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setSearchOpen(false)} sx={big}>
            {t('common.actions.close')}
          </Button>
        </DialogActions>
      </Dialog>

      <Dialog open={parkedOpen} onClose={() => setParkedOpen(false)} fullWidth maxWidth="xs">
        <DialogTitle>{t('counter.parked.title')}</DialogTitle>
        <DialogContent>
          <List>
            {sale.parked.map((d) => (
              <ListItemButton
                key={d.id}
                sx={{ minHeight: 56 }}
                onClick={() => {
                  setParkedOpen(false);
                  setReturned(null);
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
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setParkedOpen(false)} sx={big}>
            {t('common.actions.close')}
          </Button>
        </DialogActions>
      </Dialog>
    </Stack>
  );
}
