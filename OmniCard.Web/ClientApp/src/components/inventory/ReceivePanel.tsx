import { Suspense, lazy, useCallback, useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  CircularProgress,
  FormControlLabel,
  IconButton,
  InputAdornment,
  Snackbar,
  Stack,
  Switch,
  Table,
  TableBody,
  TableCell,
  TableFooter,
  TableHead,
  TableRow,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import QrCodeScannerIcon from '@mui/icons-material/QrCodeScanner';
import { api } from '../../api/client';
import type { ProductDto } from '../../api/types';
import { useSite } from '../../context/SiteContext';
import { useFormatters } from '../../i18n/format';
import { useBarcodeWedge } from '../../lib/barcodeWedge';
import { useUserPreference } from '../../lib/userPreferences';
import {
  asCode,
  emptyDefaults,
  rememberLot,
  summarize,
  type LotDefaults,
  type ReceivedRow,
} from '../../lib/inventoryModel';
import { LotDialog } from './LotDialog';
import { ProductDialog } from './ProductDialog';

const BarcodeScanner = lazy(() => import('../BarcodeScanner').then((m) => ({ default: m.BarcodeScanner })));

/** This tab's receiving session: what was received and the sticky lot fields, kept across a reload. */
const SESSION_KEY = 'omnicard.inventoryReceive';

interface Session {
  rows: ReceivedRow[];
  defaults: LotDefaults;
}

function loadSession(): Session {
  try {
    const raw = sessionStorage.getItem(SESSION_KEY);
    if (raw) {
      const parsed = JSON.parse(raw) as Partial<Session>;
      if (Array.isArray(parsed.rows) && parsed.defaults)
        return { rows: parsed.rows, defaults: { ...emptyDefaults(), ...parsed.defaults } };
    }
  } catch {
    // A broken or blocked session store starts a fresh session.
  }
  return { rows: [], defaults: emptyDefaults() };
}

/** A short, quiet confirmation tone (Web Audio; silently nothing where it isn't available). */
function chime() {
  try {
    const Ctx = window.AudioContext ?? (window as unknown as { webkitAudioContext?: typeof AudioContext }).webkitAudioContext;
    if (!Ctx) return;
    const audio = new Ctx();
    const osc = audio.createOscillator();
    const gain = audio.createGain();
    osc.type = 'sine';
    osc.frequency.value = 880;
    gain.gain.setValueAtTime(0.06, audio.currentTime);
    gain.gain.exponentialRampToValueAtTime(0.0001, audio.currentTime + 0.18);
    osc.connect(gain).connect(audio.destination);
    osc.start();
    osc.stop(audio.currentTime + 0.2);
    osc.onended = () => void audio.close();
  } catch {
    // No sound is fine.
  }
}

/**
 * Inventory ▸ Receive ("reverse register"): scan a barcode (keyboard-wedge scanner, the camera, or typed digits and
 * Enter) or type a SKU. A product that has it opens Add lot at once, with the last supplier, location and received
 * date (and that product's last cost) filled in; an unknown barcode opens New product with it filled in, then Add lot
 * for the new product. After each lot, a tone and a message confirm it and the scan box takes the next item. What was
 * received this session is listed below with its totals.
 */
export function ReceivePanel() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { siteId } = useSite();
  const [prefs, setPrefs] = useUserPreference<{ sound: boolean }>('inventoryReceive', { sound: true });
  const [text, setText] = useState('');
  const [camera, setCamera] = useState(false);
  const [looking, setLooking] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [warning, setWarning] = useState<string | null>(null);
  const [session, setSession] = useState<Session>(loadSession);
  // The product Add lot is open for (and whether it was made in this session), or the code New product is open for.
  const [lotFor, setLotFor] = useState<{ product: ProductDto; isNew: boolean } | null>(null);
  const [newFor, setNewFor] = useState<{ code: string; isBarcode: boolean } | null>(null);
  const [toast, setToast] = useState<string | null>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const busy = looking || lotFor != null || newFor != null;

  useEffect(() => {
    try {
      sessionStorage.setItem(SESSION_KEY, JSON.stringify(session));
    } catch {
      // Not kept across a reload: fine.
    }
  }, [session]);

  // Back to the scan box whenever no dialog is open, ready for the next item.
  const refocus = useCallback(() => {
    window.setTimeout(() => inputRef.current?.focus(), 0);
  }, []);
  useEffect(() => {
    if (!lotFor && !newFor && !looking) refocus();
  }, [lotFor, newFor, looking, refocus]);

  const receive = useCallback(
    async (raw: string) => {
      const code = asCode(raw);
      if (!code || busy) return;
      setText('');
      setError(null);
      setWarning(null);
      setLooking(true);
      try {
        const found = await api.inventoryLookup(code, siteId);
        if (found.product) {
          if (found.others.length > 0)
            setWarning(t('inventory.receive.sharedCode', { code: found.code, count: found.others.length + 1 }));
          setLotFor({ product: found.product, isNew: false });
        } else {
          setNewFor({ code: found.code, isBarcode: found.isBarcode });
        }
      } catch (e) {
        setError((e as Error).message);
      } finally {
        setLooking(false);
      }
    },
    [busy, siteId, t],
  );

  // A wedge scanner's burst also counts when the scan box doesn't have focus (no dialog open).
  useBarcodeWedge((code) => void receive(code), !busy);

  const openExisting = async (id: number) => {
    const all = await api.inventoryProducts({ siteId });
    const product = all.find((p) => p.id === id);
    if (product) setLotFor({ product, isNew: false });
  };

  const totals = summarize(session.rows);

  return (
    <Stack spacing={2}>
      <Card variant="outlined">
        <CardContent>
          <Stack spacing={2}>
            <TextField
              inputRef={inputRef}
              label={t('inventory.receive.scanLabel')}
              helperText={t('inventory.receive.scanHint')}
              value={text}
              autoFocus
              autoComplete="off"
              disabled={looking}
              onChange={(e) => setText(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Enter') {
                  e.preventDefault();
                  void receive(text);
                }
              }}
              slotProps={{
                input: {
                  endAdornment: (
                    <InputAdornment position="end">
                      {looking && <CircularProgress size={20} sx={{ mr: 1 }} />}
                      <Tooltip title={t('inventory.catalogPicker.scanBarcode')}>
                        <IconButton
                          edge="end"
                          aria-label={t('inventory.catalogPicker.scanBarcode')}
                          color={camera ? 'primary' : 'default'}
                          onClick={() => setCamera((c) => !c)}
                        >
                          <QrCodeScannerIcon />
                        </IconButton>
                      </Tooltip>
                    </InputAdornment>
                  ),
                },
              }}
            />
            {camera && (
              <Suspense fallback={<CircularProgress size={24} />}>
                <BarcodeScanner retail height={220} paused={busy} onCode={(c) => void receive(c)} />
              </Suspense>
            )}
            <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
              {session.defaults.source && (
                <Chip size="small" label={t('inventory.receive.stickySource', { source: session.defaults.source })} />
              )}
              {session.defaults.acquisitionDate && (
                <Chip
                  size="small"
                  label={t('inventory.receive.stickyDate', { date: fmt.date(`${session.defaults.acquisitionDate}T12:00:00`) })}
                />
              )}
              <Box sx={{ flexGrow: 1 }} />
              <FormControlLabel
                control={<Switch size="small" checked={prefs.sound} onChange={(e) => setPrefs({ sound: e.target.checked })} />}
                label={t('inventory.receive.sound')}
              />
            </Stack>
            {error && (
              <Alert severity="error" onClose={() => setError(null)}>
                {error}
              </Alert>
            )}
            {warning && (
              <Alert severity="warning" onClose={() => setWarning(null)}>
                {warning}
              </Alert>
            )}
          </Stack>
        </CardContent>
      </Card>

      <Card variant="outlined">
        <CardContent>
          <Stack direction="row" alignItems="center" sx={{ mb: 1 }}>
            <Typography variant="subtitle1" sx={{ flexGrow: 1 }}>
              {t('inventory.receive.sessionTitle')}
            </Typography>
            <Button
              size="small"
              disabled={session.rows.length === 0}
              onClick={() => {
                if (confirm(t('inventory.receive.confirmClear'))) setSession({ rows: [], defaults: emptyDefaults() });
              }}
            >
              {t('inventory.receive.clear')}
            </Button>
          </Stack>
          {session.rows.length === 0 ? (
            <Typography variant="body2" color="text.secondary">
              {t('inventory.receive.sessionEmpty')}
            </Typography>
          ) : (
            <Table size="small" aria-label={t('inventory.receive.sessionTitle')}>
              <TableHead>
                <TableRow>
                  <TableCell>{t('inventory.columns.product')}</TableCell>
                  <TableCell align="right">{t('inventory.drawer.lotColumns.qty')}</TableCell>
                  <TableCell align="right">{t('inventory.lotDialog.unitCost')}</TableCell>
                  <TableCell align="right">{t('inventory.receive.total')}</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {session.rows.map((r) => (
                  <TableRow key={r.lotId}>
                    <TableCell>
                      {r.productName}
                      {r.newProduct && <Chip size="small" sx={{ ml: 1 }} label={t('inventory.receive.newChip')} />}
                    </TableCell>
                    <TableCell align="right">{fmt.number(r.quantity)}</TableCell>
                    <TableCell align="right">{fmt.money(r.unitCost)}</TableCell>
                    <TableCell align="right">{r.unitCost == null ? '' : fmt.money(r.quantity * r.unitCost)}</TableCell>
                  </TableRow>
                ))}
              </TableBody>
              <TableFooter>
                <TableRow>
                  <TableCell>{t('inventory.receive.totals', { count: totals.lines })}</TableCell>
                  <TableCell align="right">{fmt.number(totals.units)}</TableCell>
                  <TableCell />
                  <TableCell align="right">{fmt.money(totals.cost)}</TableCell>
                </TableRow>
              </TableFooter>
            </Table>
          )}
        </CardContent>
      </Card>

      {lotFor && (
        <LotDialog
          open
          product={lotFor.product}
          initial={null}
          defaults={session.defaults}
          showSummary
          onClose={() => setLotFor(null)}
          onSaved={(lot, fields) => {
            if (!lot) return;
            const product = lotFor.product;
            setSession((s) => ({
              rows: [
                {
                  lotId: lot.id,
                  productId: product.id,
                  productName: product.name,
                  quantity: lot.quantity,
                  unitCost: lot.unitCost ?? null,
                  newProduct: lotFor.isNew,
                },
                ...s.rows,
              ],
              defaults: rememberLot(s.defaults, product.id, fields),
            }));
            if (prefs.sound) chime();
            const preOrdered = (lot.preOrders ?? []).reduce((n, p) => n + p.quantity, 0);
            setToast(
              preOrdered > 0
                ? t('inventory.receive.receivedWithPreOrders', { count: lot.quantity, name: product.name, preOrdered })
                : t('inventory.receive.received', { count: lot.quantity, name: product.name }),
            );
          }}
        />
      )}
      <ProductDialog
        open={newFor != null}
        initial={null}
        defaultGame={null}
        initialBarcode={newFor?.isBarcode ? newFor.code : null}
        initialSku={newFor && !newFor.isBarcode ? newFor.code : null}
        saveAndAddLot
        onClose={() => setNewFor(null)}
        onSaved={(_saved, created) => {
          if (created) setLotFor({ product: created, isNew: true });
        }}
        onOpenExisting={(p) => void openExisting(p.id)}
      />
      <Snackbar
        open={toast != null}
        autoHideDuration={4000}
        onClose={() => setToast(null)}
        message={toast}
        anchorOrigin={{ vertical: 'bottom', horizontal: 'center' }}
      />
    </Stack>
  );
}
