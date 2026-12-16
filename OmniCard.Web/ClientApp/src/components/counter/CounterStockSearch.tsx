import { lazy, Suspense, useEffect, useRef, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,
  InputAdornment,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import SearchIcon from '@mui/icons-material/Search';
import QrCodeScannerIcon from '@mui/icons-material/QrCodeScanner';
import AddShoppingCartIcon from '@mui/icons-material/AddShoppingCart';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { CounterStockDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { languageName } from '../../lib/languageName';
import { useBarcodeWedge } from '../../lib/barcodeWedge';

const BarcodeScanner = lazy(() => import('../BarcodeScanner').then((m) => ({ default: m.BarcodeScanner })));

/** Where a copy is kept, as one short line ("Binder A · p3 #4", "Showcase · Lane 2"). */
export function whereKept(
  t: (key: string, options?: Record<string, unknown>) => string,
  s: { locationName?: string | null; section?: string | null; page?: number | null; slot?: number | null },
): string {
  const parts = [s.locationName, s.section];
  if (s.page != null) parts.push(s.slot != null ? t('counter.pageSlot', { page: s.page, slot: s.slot }) : t('counter.page', { page: s.page }));
  return parts.filter(Boolean).join(' · ');
}

/**
 * The counter's one search box: type a name, set or number, scan a UPC or a card label with a USB scanner
 * (it types the code and presses Enter — also when the box isn't focused), or use the camera. Enter on a code that
 * finds exactly one copy puts it straight in the cart.
 */
export function CounterStockSearch({
  siteId,
  onAdd,
  busy,
  focusKey,
}: {
  siteId: number;
  onAdd: (stock: CounterStockDto) => Promise<void>;
  busy: boolean;
  /** Changes whenever the box should take focus back (after an add, a new sale…). */
  focusKey: number;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const inputRef = useRef<HTMLInputElement>(null);
  const [text, setText] = useState('');
  const [query, setQuery] = useState('');
  const [cameraOpen, setCameraOpen] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);

  useEffect(() => {
    const handle = setTimeout(() => setQuery(text.trim()), 300);
    return () => clearTimeout(handle);
  }, [text]);
  useEffect(() => {
    inputRef.current?.focus();
  }, [focusKey]);

  const results = useQuery({
    queryKey: ['counter-stock', siteId, query],
    queryFn: () => api.counterStock(query, siteId),
    enabled: query.length >= 2,
    staleTime: 5_000,
  });

  /** A code scanned or typed + Enter: one copy found → in the cart; otherwise show what was found. */
  const lookup = async (code: string) => {
    const q = code.trim();
    if (q.length < 1) return;
    setNotice(null);
    setText(q);
    setQuery(q);
    try {
      const found = await api.counterStock(q, siteId);
      const sellable = found.filter((s) => s.available > 0);
      if (sellable.length === 1 && found.length === 1) {
        await onAdd(sellable[0]);
        setText('');
        setQuery('');
      } else if (found.length === 0) {
        setNotice(t('counter.search.nothingFound', { q }));
      }
    } catch (e) {
      setNotice((e as Error).message);
    }
  };

  // A scan while the box isn't focused (after tapping the cart, say) is looked up all the same.
  useBarcodeWedge((code) => void lookup(code), !busy);

  const rows = query.length >= 2 ? (results.data ?? []) : [];

  return (
    <Stack spacing={1}>
      <TextField
        inputRef={inputRef}
        autoFocus
        fullWidth
        placeholder={t('counter.search.placeholder')}
        value={text}
        onChange={(e) => {
          setNotice(null);
          setText(e.target.value);
        }}
        onKeyDown={(e) => {
          if (e.key === 'Enter') {
            e.preventDefault();
            void lookup(text);
          } else if (e.key === 'Escape') {
            setText('');
            setQuery('');
          }
        }}
        slotProps={{
          input: {
            startAdornment: (
              <InputAdornment position="start">
                <SearchIcon />
              </InputAdornment>
            ),
            endAdornment: (
              <InputAdornment position="end">
                <Tooltip title={t('counter.search.camera')}>
                  <IconButton edge="end" onClick={() => setCameraOpen(true)} aria-label={t('counter.search.camera')}>
                    <QrCodeScannerIcon />
                  </IconButton>
                </Tooltip>
              </InputAdornment>
            ),
          },
        }}
      />
      {notice && (
        <Alert severity="info" onClose={() => setNotice(null)}>
          {notice}
        </Alert>
      )}
      {results.isError && <Alert severity="error">{(results.error as Error).message}</Alert>}
      {results.isFetching && query.length >= 2 && !results.data && <CircularProgress size={24} />}
      {query.length >= 2 && results.data && rows.length === 0 && (
        <Typography variant="body2" color="text.secondary">
          {t('counter.search.nothingFound', { q: query })}
        </Typography>
      )}
      {rows.length > 0 && (
        <Paper variant="outlined" sx={{ overflowX: 'auto' }}>
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>{t('counter.search.item')}</TableCell>
                <TableCell>{t('counter.search.where')}</TableCell>
                <TableCell align="right">{t('counter.search.available')}</TableCell>
                <TableCell align="right">{t('counter.search.price')}</TableCell>
                <TableCell />
              </TableRow>
            </TableHead>
            <TableBody>
              {rows.map((s) => (
                <TableRow key={s.lotId} hover sx={{ opacity: s.available > 0 ? 1 : 0.5 }}>
                  <TableCell>
                    <Typography variant="body2">
                      {s.name}
                      {s.isFoil ? ' ✦' : ''}
                    </Typography>
                    <Typography variant="caption" color="text.secondary" component="div">
                      {[
                        s.setName || s.setCode,
                        s.collectorNumber ? `#${s.collectorNumber}` : null,
                        s.condition,
                        s.language && s.language !== 'en' ? languageName(t, s.language) : null,
                        s.foilType,
                        s.category !== 'Single' ? t(`inventory.categories.${s.category}`, { defaultValue: s.category }) : null,
                      ]
                        .filter(Boolean)
                        .join(' · ')}
                    </Typography>
                  </TableCell>
                  <TableCell>
                    <Typography variant="caption">{whereKept(t, s)}</Typography>
                    {s.listingChannel && (
                      <Tooltip title={t('counter.search.listedHint')}>
                        <Chip
                          size="small"
                          variant="outlined"
                          color="warning"
                          label={t('counter.search.listed', { channel: t(`common.channels.${s.listingChannel}`) })}
                          sx={{ ml: 0.5 }}
                        />
                      </Tooltip>
                    )}
                  </TableCell>
                  <TableCell align="right">{fmt.number(s.available)}</TableCell>
                  <TableCell align="right">
                    {fmt.money(s.price)}
                    {s.marketPrice != null && s.marketPrice !== s.price && (
                      <Typography variant="caption" color="text.secondary" component="div">
                        {t('counter.search.market', { price: fmt.money(s.marketPrice) })}
                      </Typography>
                    )}
                  </TableCell>
                  <TableCell align="right">
                    <Tooltip title={t('counter.search.add')}>
                      <span>
                        <IconButton
                          size="small"
                          color="primary"
                          disabled={busy || s.available <= 0}
                          aria-label={t('counter.search.add')}
                          onClick={() => void onAdd(s)}
                        >
                          <AddShoppingCartIcon fontSize="small" />
                        </IconButton>
                      </span>
                    </Tooltip>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </Paper>
      )}

      <Dialog open={cameraOpen} onClose={() => setCameraOpen(false)} fullWidth maxWidth="sm">
        <DialogTitle>{t('counter.search.camera')}</DialogTitle>
        <DialogContent>
          <Box sx={{ minHeight: 280 }}>
            <Suspense fallback={<CircularProgress />}>
              {cameraOpen && (
                <BarcodeScanner
                  retail
                  height={280}
                  onCode={(code) => {
                    setCameraOpen(false);
                    void lookup(code);
                  }}
                />
              )}
            </Suspense>
          </Box>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setCameraOpen(false)}>{t('common.actions.cancel')}</Button>
        </DialogActions>
      </Dialog>
    </Stack>
  );
}
