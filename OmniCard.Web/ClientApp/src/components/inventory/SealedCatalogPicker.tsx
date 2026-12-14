import { Suspense, lazy, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useQuery } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,
  InputAdornment,
  List,
  ListItemButton,
  MenuItem,
  Stack,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import QrCodeScannerIcon from '@mui/icons-material/QrCodeScanner';
import { api } from '../../api/client';
import type { SealedCatalogProductDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { SelectField } from '../SelectField';

const BarcodeScanner = lazy(() => import('../BarcodeScanner').then((m) => ({ default: m.BarcodeScanner })));

/** A barcode typed or scanned: digits only, at least 8 of them (spaces and dashes allowed). */
export function asBarcode(text: string): string | null {
  const trimmed = text.trim();
  if (!/^[\d\s-]+$/.test(trimmed)) return null;
  const digits = trimmed.replace(/\D/g, '');
  return digits.length >= 8 ? digits : null;
}

/** One catalog product: picture, name, set and type, release date and market price. */
export function SealedCatalogRow({ product }: { product: SealedCatalogProductDto }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const details = [
    product.setName,
    product.setCode,
    t(`inventory.categories.${product.category}`, { defaultValue: product.category }),
    product.releasedOn ? fmt.date(product.releasedOn) : null,
  ].filter(Boolean);
  return (
    <Stack direction="row" spacing={1.5} alignItems="center" sx={{ width: '100%', minWidth: 0 }}>
      <Box
        sx={{
          width: 48,
          height: 48,
          flexShrink: 0,
          borderRadius: 1,
          bgcolor: 'action.hover',
          overflow: 'hidden',
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'center',
        }}
      >
        {product.imageUrl && (
          <img
            src={product.imageUrl}
            alt=""
            loading="lazy"
            style={{ maxWidth: '100%', maxHeight: '100%', objectFit: 'contain' }}
          />
        )}
      </Box>
      <Box sx={{ flexGrow: 1, minWidth: 0 }}>
        <Typography variant="body2" noWrap title={product.name}>
          {product.name}
        </Typography>
        <Typography variant="caption" color="text.secondary" noWrap component="div">
          {details.join(' · ')}
        </Typography>
      </Box>
      <Typography variant="body2" sx={{ flexShrink: 0 }}>
        {product.marketPrice != null ? fmt.money(product.marketPrice) : t('inventory.catalogPicker.noPrice')}
      </Typography>
    </Stack>
  );
}

/**
 * Finds a product in the sealed catalog (TCGplayer's sealed products): type a name, set or barcode, or scan
 * the box's barcode with the camera. A barcode not in the catalog is looked up in a public barcode database
 * and the catalog products with a similar name are offered.
 */
export function SealedCatalogPicker({
  open,
  game,
  initialQuery = '',
  onClose,
  onPick,
}: {
  open: boolean;
  /** The game to search first; the user can change it. */
  game: string;
  initialQuery?: string;
  onClose: () => void;
  /** `scannedUpc` is the barcode searched for when the pick came from a barcode search (it may differ from
   *  the catalog product's own UPC, or the catalog may have none). */
  onPick: (product: SealedCatalogProductDto, scannedUpc?: string) => void;
}) {
  const { t } = useTranslation();
  const games = useQuery({ queryKey: ['games'], queryFn: api.games, enabled: open });
  const [searchGame, setSearchGame] = useState(game);
  const [text, setText] = useState(initialQuery);
  const [query, setQuery] = useState(initialQuery);
  const [camera, setCamera] = useState(false);

  // Start fresh each time the dialog opens.
  const [wasOpen, setWasOpen] = useState(false);
  if (open !== wasOpen) {
    setWasOpen(open);
    if (open) {
      setSearchGame(game);
      setText(initialQuery);
      setQuery(initialQuery);
      setCamera(false);
    }
  }

  // Search as the user types, a moment after they stop.
  useEffect(() => {
    const id = window.setTimeout(() => setQuery(text), 300);
    return () => window.clearTimeout(id);
  }, [text]);

  const barcode = asBarcode(query);
  const search = useQuery({
    queryKey: ['sealed-catalog-search', searchGame, query],
    queryFn: () => api.inventoryCatalogSearch(query, searchGame, 50),
    enabled: open && barcode == null,
  });
  const lookup = useQuery({
    queryKey: ['sealed-catalog-upc', searchGame, barcode],
    queryFn: () => api.inventoryUpcLookup(barcode!, searchGame),
    enabled: open && barcode != null,
  });

  const loading = barcode ? lookup.isFetching : search.isFetching;
  const error = (barcode ? lookup.error : search.error) as Error | null;
  const results = barcode ? (lookup.data?.exact ?? []) : (search.data ?? []);
  const similar = barcode && lookup.data && lookup.data.exact.length === 0 ? lookup.data.similar : [];

  const pick = (p: SealedCatalogProductDto) => {
    onPick(p, barcode ?? undefined);
    onClose();
  };

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>{t('inventory.catalogPicker.title')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
            <SelectField
              size="small"
              label={t('common.labels.game')}
              value={searchGame}
              onChange={(e) => setSearchGame(e.target.value)}
              sx={{ minWidth: 180 }}
            >
              {games.data?.map((g) => (
                <MenuItem key={g.id} value={g.id}>
                  {g.displayName}
                </MenuItem>
              ))}
            </SelectField>
            <TextField
              size="small"
              fullWidth
              autoFocus
              label={t('inventory.catalogPicker.search')}
              placeholder={t('inventory.catalogPicker.searchPlaceholder')}
              value={text}
              onChange={(e) => setText(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Enter') {
                  // A barcode scanner types the code and presses Enter: search at once.
                  e.preventDefault();
                  setQuery(text);
                  const only = barcode ? lookup.data?.exact : search.data;
                  if (only?.length === 1 && text === query) pick(only[0]);
                }
              }}
              slotProps={{
                input: {
                  endAdornment: (
                    <InputAdornment position="end">
                      <Tooltip title={t('inventory.catalogPicker.scanBarcode')}>
                        <IconButton
                          size="small"
                          edge="end"
                          aria-label={t('inventory.catalogPicker.scanBarcode')}
                          color={camera ? 'primary' : 'default'}
                          onClick={() => setCamera((c) => !c)}
                        >
                          <QrCodeScannerIcon fontSize="small" />
                        </IconButton>
                      </Tooltip>
                    </InputAdornment>
                  ),
                },
              }}
            />
          </Stack>

          {camera && (
            <Suspense fallback={<CircularProgress size={24} />}>
              <BarcodeScanner
                retail
                height={220}
                onCode={(code) => {
                  const digits = asBarcode(code);
                  if (!digits) return;
                  setText(digits);
                  setQuery(digits);
                  setCamera(false);
                }}
              />
            </Suspense>
          )}

          {error && <Alert severity="error">{error.message}</Alert>}

          {barcode && lookup.data && lookup.data.exact.length === 0 && (
            <Alert severity="info">
              {lookup.data.title
                ? t('inventory.catalogPicker.barcodeKnownAs', { title: lookup.data.title })
                : t('inventory.catalogPicker.barcodeUnknown')}
            </Alert>
          )}

          <Box sx={{ minHeight: 240, maxHeight: 420, overflowY: 'auto' }}>
            {loading && !results.length && !similar.length ? (
              <CircularProgress size={24} />
            ) : results.length === 0 && similar.length === 0 ? (
              !barcode && (
                <Typography variant="body2" color="text.secondary">
                  {query.trim() ? t('inventory.catalogPicker.noMatches') : t('inventory.catalogPicker.empty')}
                </Typography>
              )
            ) : (
              <>
                <List dense disablePadding>
                  {results.map((p) => (
                    <ListItemButton key={p.productId} onClick={() => pick(p)}>
                      <SealedCatalogRow product={p} />
                    </ListItemButton>
                  ))}
                </List>
                {similar.length > 0 && (
                  <>
                    <Typography variant="subtitle2" sx={{ mt: 1 }}>
                      {t('inventory.catalogPicker.similarHeading')}
                    </Typography>
                    <List dense disablePadding>
                      {similar.map((p) => (
                        <ListItemButton key={p.productId} onClick={() => pick(p)}>
                          <SealedCatalogRow product={p} />
                        </ListItemButton>
                      ))}
                    </List>
                  </>
                )}
              </>
            )}
          </Box>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
      </DialogActions>
    </Dialog>
  );
}
