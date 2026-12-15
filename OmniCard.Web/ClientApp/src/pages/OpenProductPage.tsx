import { lazy, Suspense, useEffect, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  Checkbox,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  IconButton,
  InputAdornment,
  List,
  ListItemButton,
  ListItemText,
  Paper,
  Radio,
  Stack,
  Tab,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  Tabs,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Tooltip,
  Typography,
} from '@mui/material';
import QrCodeScannerIcon from '@mui/icons-material/QrCodeScanner';
import DeleteIcon from '@mui/icons-material/Delete';
import AddIcon from '@mui/icons-material/Add';
import StyleIcon from '@mui/icons-material/Style';
import UndoIcon from '@mui/icons-material/Undo';
import PhotoCameraIcon from '@mui/icons-material/PhotoCamera';
import { api } from '../api/client';
import type {
  OpenableLotDto,
  OpeningDto,
  OpeningSplit,
  OpenProductDto,
  OpenProductRowRequest,
  ProductDto,
} from '../api/types';
import { asBarcode } from '../components/inventory/SealedCatalogPicker';
import { LocationPickerField } from '../components/LocationPickerField';
import { useSite } from '../context/SiteContext';
import { usePermissions } from '../context/usePermissions';
import { useFormatters } from '../i18n/format';
import { openingUnitCosts } from '../lib/openingMath';
import { ProductDialog } from './InventoryPage';

const BarcodeScanner = lazy(() => import('../components/BarcodeScanner').then((m) => ({ default: m.BarcodeScanner })));

/** One row of what came out, as edited on the page. `quantity` is the total (not per opened copy). */
interface RowState {
  key: string;
  kind: 'Product' | 'Cards';
  productId?: number;
  name?: string;
  setCode?: string | null;
  game?: string | null;
  quantity: number;
  locationId: number | null;
  /** What one item is worth, for a split by value (text as typed). */
  value: string;
}

let rowSeq = 0;
const newKey = () => `r${++rowSeq}`;

type PageTab = 'open' | 'history';

/**
 * Inventory ▸ Open product: scan (or search) a sealed product, open copies of one of its lots, say what was inside
 * and where it goes; the opened copies' cost is shared among what came out (evenly or by value). Cards to scan make
 * no lot: the page says what each card cost and hands that price to the Scan page. History lists past openings,
 * with Undo while nothing that came out has changed.
 */
export function OpenProductPage() {
  const { t } = useTranslation();
  const [params, setParams] = useSearchParams();
  const tab: PageTab = params.get('tab') === 'history' ? 'history' : 'open';

  return (
    <Stack spacing={2}>
      <Box>
        <Typography variant="h4">{t('inventory.open.title')}</Typography>
        <Typography variant="body2" color="text.secondary">
          {t('inventory.open.intro')}
        </Typography>
      </Box>
      <Tabs
        value={tab}
        onChange={(_, v: PageTab) => {
          const next = new URLSearchParams(params);
          if (v === 'history') next.set('tab', 'history');
          else next.delete('tab');
          setParams(next, { replace: true });
        }}
      >
        <Tab value="open" label={t('inventory.open.tabs.open')} />
        <Tab value="history" label={t('inventory.open.tabs.history')} />
      </Tabs>
      {tab === 'open' ? <OpenTab /> : <HistoryTab />}
    </Stack>
  );
}

// ── Open ─────────────────────────────────────────────────────────────────────────────────────────

function OpenTab() {
  const [params, setParams] = useSearchParams();
  const productId = Number(params.get('product')) || null;
  const lotId = Number(params.get('lot')) || null;
  const [done, setDone] = useState<OpeningDto | null>(null);

  const pick = (id: number | null) => {
    const next = new URLSearchParams(params);
    next.delete('lot');
    if (id == null) next.delete('product');
    else next.set('product', String(id));
    setParams(next, { replace: true });
  };

  if (done)
    return (
      <OpenedSummary
        opening={done}
        onAnother={() => {
          setDone(null);
          pick(null);
        }}
        onUndone={(o) => setDone(o)}
      />
    );
  if (productId == null) return <FindProduct onPick={pick} />;
  return <OpenForm key={productId} productId={productId} lotId={lotId} onBack={() => pick(null)} onOpened={setDone} />;
}

/** Step 1: scan the barcode or search, then pick the product. */
function FindProduct({ onPick }: { onPick: (productId: number) => void }) {
  const { t } = useTranslation();
  const { siteId } = useSite();
  const [text, setText] = useState('');
  const [query, setQuery] = useState('');
  const [camera, setCamera] = useState(false);
  const found = useQuery({
    queryKey: ['open-find', query, siteId ?? null],
    queryFn: () => api.openFind(query, siteId),
    enabled: query !== '',
  });

  // A scanned barcode that names exactly one product you hold goes straight to it.
  const lastAuto = useRef('');
  useEffect(() => {
    const rows = found.data;
    if (!rows || !asBarcode(query) || lastAuto.current === query) return;
    const held = rows.filter((p) => p.totalQuantity > 0);
    if (held.length === 1) {
      lastAuto.current = query;
      onPick(held[0].id);
    }
  }, [found.data, query, onPick]);

  const submit = (value: string) => {
    const code = asBarcode(value);
    setQuery((code ?? value).trim());
  };

  return (
    <Card variant="outlined">
      <CardContent>
        <Stack spacing={2}>
          <TextField
            label={t('inventory.open.find.label')}
            helperText={t('inventory.open.find.hint')}
            value={text}
            autoFocus
            onChange={(e) => setText(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === 'Enter') {
                e.preventDefault();
                submit(text);
              }
            }}
            slotProps={{
              input: {
                endAdornment: (
                  <InputAdornment position="end">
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
              <BarcodeScanner
                retail
                height={220}
                paused={found.isFetching}
                onCode={(c) => {
                  const digits = asBarcode(c);
                  if (digits) {
                    setText(digits);
                    setQuery(digits);
                  }
                }}
              />
            </Suspense>
          )}
          {found.isFetching && <CircularProgress size={24} />}
          {found.error && <Alert severity="error">{(found.error as Error).message}</Alert>}
          {found.data && found.data.length === 0 && (
            <Alert severity="info">
              {asBarcode(query) ? t('inventory.open.find.noBarcode', { code: query }) : t('inventory.open.find.none')}
            </Alert>
          )}
          {found.data && found.data.length > 0 && (
            <Paper variant="outlined">
              <List dense disablePadding>
                {found.data.map((p) => (
                  <ListItemButton key={p.id} onClick={() => onPick(p.id)}>
                    <ListItemText
                      primary={p.name}
                      secondary={[
                        p.setCode?.toUpperCase(),
                        t(`inventory.categories.${p.category}`, { defaultValue: p.category }),
                        t('inventory.open.find.held', { count: p.totalQuantity }),
                      ]
                        .filter(Boolean)
                        .join(' · ')}
                    />
                  </ListItemButton>
                ))}
              </List>
            </Paper>
          )}
        </Stack>
      </CardContent>
    </Card>
  );
}

/** The rows a product's saved contents give for `copies` opened copies, going to `locationId`. */
function rowsFromContents(data: OpenProductDto, copies: number, locationId: number | null): RowState[] {
  return data.contents.map((c) => ({
    key: newKey(),
    kind: c.kind,
    productId: c.productId ?? undefined,
    name: c.name ?? undefined,
    setCode: c.setCode,
    game: c.game ?? data.product.game,
    quantity: c.quantity * copies,
    locationId: c.kind === 'Product' ? locationId : null,
    value: c.marketPrice != null && c.marketPrice > 0 ? String(c.marketPrice) : '',
  }));
}

/** Steps 2 and 3: pick the lot and how many, say what was inside and where it goes, check the cost, open. */
/** What the Open form holds, to tell whether Cancel would throw anything away. */
function formKey(
  lotId: number | null,
  copies: number,
  cost: string,
  rows: RowState[],
  split: OpeningSplit,
  note: string,
): string {
  return JSON.stringify({ lotId, copies, cost, rows, split, note: note.trim() });
}

function OpenForm({
  productId,
  lotId,
  onBack,
  onOpened,
}: {
  productId: number;
  lotId: number | null;
  onBack: () => void;
  onOpened: (opening: OpeningDto) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { siteId, multiSite } = useSite();
  const query = useQuery({
    queryKey: ['open-product', productId, siteId ?? null],
    queryFn: () => api.openProduct(productId, siteId),
  });
  const data = query.data;

  const [selectedLot, setSelectedLot] = useState<number | null>(null);
  const [copies, setCopies] = useState(1);
  const [cost, setCost] = useState('');
  const [rows, setRows] = useState<RowState[]>([]);
  const [split, setSplit] = useState<OpeningSplit>('Even');
  const [remember, setRemember] = useState(true);
  const [note, setNote] = useState('');
  const [picking, setPicking] = useState(false);

  const lot: OpenableLotDto | undefined = data?.lots.find((l) => l.lotId === selectedLot);

  // Once loaded: the lot asked for, else the oldest with a free copy; the saved contents, going where the lot is.
  const [initialized, setInitialized] = useState(false);
  const [initialForm, setInitialForm] = useState('');
  if (data && !initialized) {
    setInitialized(true);
    const first =
      data.lots.find((l) => l.lotId === lotId && l.free > 0) ?? data.lots.find((l) => l.free > 0) ?? data.lots[0];
    const firstRows = rowsFromContents(data, 1, first?.locationId ?? null);
    setSelectedLot(first?.lotId ?? null);
    setRows(firstRows);
    setRemember(data.contents.length === 0);
    setInitialForm(formKey(first?.lotId ?? null, 1, '', firstRows, 'Even', ''));
  }

  // Cancel throws the form away (nothing is saved before Open); it asks first once something was typed or changed.
  const cancel = () => {
    const changed = initialized && formKey(selectedLot, copies, cost, rows, split, note) !== initialForm;
    if (!changed || confirm(t('inventory.open.form.cancelConfirm'))) onBack();
  };

  // Opening more copies scales the rows, as long as each still divides by the copies opened before.
  const changeCopies = (next: number) => {
    const n = Math.max(1, Math.min(lot?.free || 1, next));
    if (n !== copies && rows.every((r) => r.quantity % copies === 0))
      setRows((rs) => rs.map((r) => ({ ...r, quantity: (r.quantity / copies) * n })));
    setCopies(n);
  };

  // Another lot starts again at one copy (the rows scale back with it).
  const selectLot = (id: number) => {
    if (copies !== 1 && rows.every((r) => r.quantity % copies === 0))
      setRows((rs) => rs.map((r) => ({ ...r, quantity: r.quantity / copies })));
    setCopies(1);
    setSelectedLot(id);
  };

  const unitCost = lot?.unitCost ?? (cost.trim() === '' ? null : Number(cost));
  const totalCost = unitCost != null && Number.isFinite(unitCost) ? Math.round(unitCost * copies * 10000) / 10000 : null;
  const shares = rows.map((r) => ({ quantity: r.quantity, value: Number(r.value) || 0 }));
  const unitCosts = totalCost != null ? openingUnitCosts(totalCost, split, shares) : [];
  const allocated = unitCosts.reduce((sum, u, i) => sum + u * rows[i].quantity, 0);

  const patch = (key: string, change: Partial<RowState>) =>
    setRows((rs) => rs.map((r) => (r.key === key ? { ...r, ...change } : r)));

  const problems: string[] = [];
  if (!lot) problems.push(t('inventory.open.form.pickLot'));
  else if (lot.free < 1) problems.push(t('inventory.open.form.noneFree'));
  if (lot && lot.unitCost == null && (cost.trim() === '' || !(Number(cost) >= 0)))
    problems.push(t('inventory.open.form.needCost'));
  if (rows.length === 0) problems.push(t('inventory.open.form.needRows'));
  if (rows.some((r) => !(r.quantity >= 1))) problems.push(t('inventory.open.form.needQuantity'));
  if (split === 'ByValue' && rows.some((r) => !(Number(r.value) > 0))) problems.push(t('inventory.open.form.needValue'));

  const open = useMutation({
    mutationFn: () =>
      api.open({
        lotId: lot!.lotId,
        quantity: copies,
        unitCost: lot!.unitCost == null ? Number(cost) : null,
        split,
        rows: rows.map(
          (r): OpenProductRowRequest => ({
            kind: r.kind,
            productId: r.kind === 'Product' ? r.productId : null,
            quantity: r.quantity,
            locationId: r.kind === 'Product' ? r.locationId : null,
            lane: null,
            valueEach: split === 'ByValue' ? Number(r.value) : null,
          }),
        ),
        rememberContents: remember,
        note: note.trim() || null,
      }),
    onSuccess: (opening) => {
      qc.invalidateQueries({ queryKey: ['inventory-products'] });
      qc.invalidateQueries({ queryKey: ['inventory-lots'] });
      qc.invalidateQueries({ queryKey: ['inventory-valuation'] });
      qc.invalidateQueries({ queryKey: ['open-product'] });
      qc.invalidateQueries({ queryKey: ['openings'] });
      onOpened(opening);
    },
  });

  if (query.isLoading) return <CircularProgress />;
  if (query.error || !data)
    return <Alert severity="error">{(query.error as Error | null)?.message ?? t('common.states.error')}</Alert>;

  const product = data.product;
  return (
    <Stack spacing={2}>
      <Card variant="outlined">
        <CardContent>
          <Stack direction="row" spacing={2} alignItems="flex-start">
            {product.imageUri && (
              <Box
                component="img"
                src={product.imageUri}
                alt=""
                sx={{ width: 88, maxHeight: 110, objectFit: 'contain', borderRadius: 1, flexShrink: 0 }}
              />
            )}
            <Box sx={{ flexGrow: 1, minWidth: 0 }}>
              <Typography variant="h6">{product.name}</Typography>
              <Typography variant="body2" color="text.secondary">
                {[
                  product.setCode?.toUpperCase(),
                  t(`inventory.categories.${product.category}`, { defaultValue: product.category }),
                  product.lastMarketPrice != null
                    ? t('inventory.drawer.market', { price: fmt.money(product.lastMarketPrice) })
                    : null,
                ]
                  .filter(Boolean)
                  .join(' · ')}
              </Typography>
            </Box>
            <Button onClick={onBack}>{t('inventory.open.form.otherProduct')}</Button>
          </Stack>

          <Typography variant="subtitle2" sx={{ mt: 2, mb: 1 }}>
            {t('inventory.open.form.whichCopies')}
          </Typography>
          {data.lots.length === 0 ? (
            <Alert severity="warning">{t('inventory.open.form.noLots')}</Alert>
          ) : (
            <TableContainer component={Paper} variant="outlined">
              <Table size="small">
                <TableHead>
                  <TableRow>
                    <TableCell padding="checkbox" />
                    <TableCell>{t('inventory.drawer.lotColumns.location')}</TableCell>
                    <TableCell align="right">{t('inventory.drawer.lotColumns.cost')}</TableCell>
                    <TableCell align="right">{t('inventory.open.form.free')}</TableCell>
                  </TableRow>
                </TableHead>
                <TableBody>
                  {data.lots.map((l) => (
                    <TableRow
                      key={l.lotId}
                      hover
                      selected={l.lotId === selectedLot}
                      onClick={() => selectLot(l.lotId)}
                      sx={{ cursor: 'pointer' }}
                    >
                      <TableCell padding="checkbox">
                        <Radio size="small" checked={l.lotId === selectedLot} />
                      </TableCell>
                      <TableCell>
                        {l.locationName ?? t('inventory.lotDialog.none')}
                        {l.section ? ` ▸ ${l.section}` : ''}
                        {multiSite && l.siteName && (
                          <Typography variant="caption" color="text.secondary" display="block">
                            {l.siteName}
                          </Typography>
                        )}
                      </TableCell>
                      <TableCell align="right">
                        {l.unitCost != null ? fmt.money(l.unitCost) : t('inventory.open.form.noCost')}
                      </TableCell>
                      <TableCell align="right">
                        {t('inventory.open.form.freeOf', { free: l.free, count: l.quantity })}
                        {(l.listed > 0 || l.reserved > 0) && (
                          <Typography variant="caption" color="text.secondary" display="block">
                            {[
                              l.reserved > 0 ? t('inventory.open.form.reserved', { count: l.reserved }) : null,
                              l.listed > 0 ? t('inventory.open.form.listed', { count: l.listed }) : null,
                            ]
                              .filter(Boolean)
                              .join(' · ')}
                          </Typography>
                        )}
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </TableContainer>
          )}

          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} sx={{ mt: 2 }}>
            <TextField
              label={t('inventory.open.form.copies')}
              type="number"
              value={copies}
              onChange={(e) => changeCopies(Math.floor(Number(e.target.value) || 1))}
              slotProps={{ htmlInput: { min: 1, max: lot?.free ?? 1 } }}
              sx={{ width: { sm: 140 } }}
              disabled={!lot || lot.free < 1}
            />
            {lot && lot.unitCost == null && (
              <TextField
                label={t('inventory.open.form.costEach')}
                helperText={t('inventory.open.form.costEachHint')}
                type="number"
                value={cost}
                onChange={(e) => setCost(e.target.value)}
                slotProps={{ htmlInput: { min: 0, step: '0.01' } }}
                required
              />
            )}
          </Stack>
        </CardContent>
      </Card>

      <Card variant="outlined">
        <CardContent>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} alignItems={{ sm: 'center' }} sx={{ mb: 1 }}>
            <Typography variant="subtitle1" sx={{ flexGrow: 1 }}>
              {t('inventory.open.form.inside')}
            </Typography>
            <ToggleButtonGroup
              size="small"
              exclusive
              value={split}
              onChange={(_, v: OpeningSplit | null) => v && setSplit(v)}
            >
              <ToggleButton value="Even">{t('inventory.open.split.Even')}</ToggleButton>
              <ToggleButton value="ByValue">{t('inventory.open.split.ByValue')}</ToggleButton>
            </ToggleButtonGroup>
          </Stack>
          <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
            {split === 'Even' ? t('inventory.open.split.evenHint') : t('inventory.open.split.byValueHint')}
          </Typography>

          <Stack spacing={1.5}>
            {rows.map((r, i) => (
              <Paper key={r.key} variant="outlined" sx={{ p: 1.5 }}>
                <Stack direction={{ xs: 'column', md: 'row' }} spacing={1.5} alignItems={{ md: 'center' }}>
                  <Box sx={{ flexGrow: 1, minWidth: 0 }}>
                    {r.kind === 'Cards' ? (
                      <Stack direction="row" spacing={1} alignItems="center">
                        <StyleIcon fontSize="small" color="action" />
                        <Typography>{t('inventory.open.form.cardsRow')}</Typography>
                      </Stack>
                    ) : (
                      <>
                        <Typography noWrap>{r.name}</Typography>
                        {r.setCode && (
                          <Typography variant="caption" color="text.secondary">
                            {r.setCode.toUpperCase()}
                          </Typography>
                        )}
                      </>
                    )}
                  </Box>
                  <TextField
                    size="small"
                    label={r.kind === 'Cards' ? t('inventory.open.form.cardCount') : t('common.labels.quantity')}
                    type="number"
                    value={r.quantity}
                    onChange={(e) => patch(r.key, { quantity: Math.max(1, Math.floor(Number(e.target.value) || 1)) })}
                    slotProps={{ htmlInput: { min: 1 } }}
                    sx={{ width: 110 }}
                  />
                  {r.kind === 'Product' && (
                    <LocationPickerField
                      size="small"
                      label={t('inventory.open.form.goesTo')}
                      value={r.locationId}
                      onChange={(id) => patch(r.key, { locationId: id })}
                      clearable
                      emptyText={t('inventory.lotDialog.none')}
                      cardGames={r.game ? [r.game] : undefined}
                      sx={{ minWidth: 200 }}
                    />
                  )}
                  {split === 'ByValue' && (
                    <TextField
                      size="small"
                      label={t('inventory.open.form.valueEach')}
                      type="number"
                      value={r.value}
                      onChange={(e) => patch(r.key, { value: e.target.value })}
                      slotProps={{ htmlInput: { min: 0, step: '0.01' } }}
                      sx={{ width: 120 }}
                    />
                  )}
                  <Box sx={{ minWidth: 120, textAlign: { md: 'right' } }}>
                    <Typography variant="body2">
                      {unitCosts[i] != null
                        ? t('inventory.open.form.each', { cost: fmt.money(unitCosts[i]) })
                        : '—'}
                    </Typography>
                    {unitCosts[i] != null && (
                      <Typography variant="caption" color="text.secondary">
                        {fmt.money(unitCosts[i] * r.quantity)}
                      </Typography>
                    )}
                  </Box>
                  <IconButton
                    aria-label={t('common.actions.remove')}
                    onClick={() => setRows((rs) => rs.filter((x) => x.key !== r.key))}
                  >
                    <DeleteIcon fontSize="small" />
                  </IconButton>
                </Stack>
              </Paper>
            ))}
            {rows.length === 0 && (
              <Typography variant="body2" color="text.secondary">
                {t('inventory.open.form.noRows')}
              </Typography>
            )}
          </Stack>

          <Stack direction="row" spacing={1} sx={{ mt: 2 }} flexWrap="wrap" useFlexGap>
            <Button startIcon={<AddIcon />} onClick={() => setPicking(true)}>
              {t('inventory.open.form.addProduct')}
            </Button>
            <Button
              startIcon={<StyleIcon />}
              onClick={() =>
                setRows((rs) => [
                  ...rs,
                  { key: newKey(), kind: 'Cards', quantity: 1, locationId: null, value: '' },
                ])
              }
            >
              {t('inventory.open.form.addCards')}
            </Button>
          </Stack>

          <Stack spacing={1} sx={{ mt: 2 }}>
            <FormControlLabel
              control={<Checkbox checked={remember} onChange={(e) => setRemember(e.target.checked)} />}
              label={t('inventory.open.form.remember')}
            />
            <TextField
              size="small"
              label={t('inventory.open.form.note')}
              value={note}
              onChange={(e) => setNote(e.target.value)}
              slotProps={{ htmlInput: { maxLength: 500 } }}
            />
          </Stack>
        </CardContent>
      </Card>

      <Paper variant="outlined" sx={{ p: 2 }}>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} alignItems={{ sm: 'center' }}>
          <Box sx={{ flexGrow: 1 }}>
            {totalCost != null ? (
              <>
                <Typography>
                  {t('inventory.open.form.totalLine', {
                    count: copies,
                    cost: fmt.money(totalCost),
                    allocated: fmt.money(allocated),
                  })}
                </Typography>
              </>
            ) : (
              <Typography color="text.secondary">{t('inventory.open.form.needCost')}</Typography>
            )}
            {problems.length > 0 && (
              <Typography variant="body2" color="warning.main">
                {problems[0]}
              </Typography>
            )}
          </Box>
          <Button size="large" onClick={cancel} disabled={open.isPending}>
            {t('common.actions.cancel')}
          </Button>
          <Button
            variant="contained"
            size="large"
            disabled={problems.length > 0 || open.isPending}
            onClick={() => open.mutate()}
          >
            {open.isPending ? t('common.states.saving') : t('inventory.open.form.open', { count: copies })}
          </Button>
        </Stack>
        {open.error && (
          <Alert severity="error" sx={{ mt: 2 }}>
            {(open.error as Error).message}
          </Alert>
        )}
      </Paper>

      <ChildProductPicker
        open={picking}
        source={product}
        onClose={() => setPicking(false)}
        onPick={(p) => {
          setPicking(false);
          setRows((rs) => [
            ...rs,
            {
              key: newKey(),
              kind: 'Product',
              productId: p.id,
              name: p.name,
              setCode: p.setCode,
              game: p.game,
              quantity: copies,
              locationId: lot?.locationId ?? null,
              value: p.lastMarketPrice != null && p.lastMarketPrice > 0 ? String(p.lastMarketPrice) : '',
            },
          ]);
        }}
      />
    </Stack>
  );
}

/** Picks the product that came out (searches Inventory, starting with the source's set); can make a new one. */
function ChildProductPicker({
  open,
  source,
  onClose,
  onPick,
}: {
  open: boolean;
  source: ProductDto;
  onClose: () => void;
  onPick: (product: ProductDto) => void;
}) {
  const { t } = useTranslation();
  const { can } = usePermissions();
  const [text, setText] = useState('');
  const [creating, setCreating] = useState(false);
  const [wasOpen, setWasOpen] = useState(false);
  if (open !== wasOpen) setWasOpen(open);
  if (open && !wasOpen) setText(source.setCode ?? '');
  const query = text.trim();
  const found = useQuery({
    queryKey: ['open-find', query, 'child'],
    queryFn: () => api.openFind(query),
    enabled: open && query !== '',
  });
  // Packs first (what a box usually holds), never the product being opened.
  const rows = useMemo(
    () =>
      (found.data ?? [])
        .filter((p) => p.id !== source.id)
        .sort((a, b) => Number(b.category === 'Pack') - Number(a.category === 'Pack') || a.name.localeCompare(b.name)),
    [found.data, source.id],
  );

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>{t('inventory.open.picker.title')}</DialogTitle>
      <DialogContent>
        <TextField
          autoFocus
          fullWidth
          sx={{ mt: 1 }}
          label={t('inventory.open.picker.search')}
          value={text}
          onChange={(e) => setText(e.target.value)}
        />
        {found.isFetching && <CircularProgress size={20} sx={{ mt: 1 }} />}
        {found.data && rows.length === 0 && (
          <Alert severity="info" sx={{ mt: 2 }}>
            {t('inventory.open.picker.none')}
          </Alert>
        )}
        <List dense>
          {rows.map((p) => (
            <ListItemButton key={p.id} onClick={() => onPick(p)}>
              <ListItemText
                primary={p.name}
                secondary={[
                  p.setCode?.toUpperCase(),
                  t(`inventory.categories.${p.category}`, { defaultValue: p.category }),
                ]
                  .filter(Boolean)
                  .join(' · ')}
              />
            </ListItemButton>
          ))}
        </List>
      </DialogContent>
      <DialogActions>
        {can('inventory.create') && (
          <Button startIcon={<AddIcon />} onClick={() => setCreating(true)} sx={{ mr: 'auto' }}>
            {t('inventory.open.picker.newProduct')}
          </Button>
        )}
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
      </DialogActions>
      <ProductDialog
        open={creating}
        initial={null}
        defaultGame={source.game}
        onClose={() => setCreating(false)}
        onSaved={(p) => {
          setCreating(false);
          void api.openFind(p.name).then((list) => {
            const made = list.find((x) => x.id === p.id);
            if (made) onPick(made);
          });
        }}
        onOpenExisting={(p) => {
          setCreating(false);
          setText(p.name);
        }}
      />
    </Dialog>
  );
}

/** After an opening: what came out at what cost, the per-card cost and Scan these cards, Undo. */
function OpenedSummary({
  opening,
  onAnother,
  onUndone,
}: {
  opening: OpeningDto;
  onAnother: () => void;
  onUndone: (o: OpeningDto) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const navigate = useNavigate();
  const undo = useUndo(onUndone);
  return (
    <Card variant="outlined">
      <CardContent>
        <Stack spacing={2}>
          <Alert severity={opening.undoneAt ? 'info' : 'success'}>
            {opening.undoneAt
              ? t('inventory.open.done.undone', { count: opening.quantity, name: opening.productName })
              : t('inventory.open.done.opened', {
                  count: opening.quantity,
                  name: opening.productName,
                  cost: fmt.money(opening.totalCost),
                })}
          </Alert>
          <OutputsTable opening={opening} />
          {opening.cards > 0 && opening.cardUnitCost != null && !opening.undoneAt && (
            <Paper variant="outlined" sx={{ p: 2 }}>
              <Typography variant="h5">
                {t('inventory.open.done.perCard', { cost: fmt.money(opening.cardUnitCost) })}
              </Typography>
              <Typography variant="body2" color="text.secondary" sx={{ mb: 1 }}>
                {t('inventory.open.done.perCardHint', {
                  count: opening.cards,
                  exact: fmt.number(opening.cardUnitCost, { maximumFractionDigits: 4 }),
                })}
              </Typography>
              <Button
                variant="contained"
                startIcon={<PhotoCameraIcon />}
                onClick={() => navigate(`/scan?opening=${opening.id}`)}
              >
                {t('inventory.open.done.scanCards')}
              </Button>
            </Paper>
          )}
          {opening.contentsSaved && (
            <Typography variant="body2" color="text.secondary">
              {t('inventory.open.done.contentsSaved')}
            </Typography>
          )}
          {undo.error && <Alert severity="error">{(undo.error as Error).message}</Alert>}
          <Stack direction="row" spacing={1}>
            <Button variant="contained" onClick={onAnother}>
              {t('inventory.open.done.another')}
            </Button>
            {opening.canUndo && (
              <Button startIcon={<UndoIcon />} onClick={() => undo.run(opening)} disabled={undo.isPending}>
                {t('inventory.open.undo')}
              </Button>
            )}
          </Stack>
        </Stack>
      </CardContent>
    </Card>
  );
}

function OutputsTable({ opening }: { opening: OpeningDto }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  return (
    <TableContainer component={Paper} variant="outlined">
      <Table size="small">
        <TableHead>
          <TableRow>
            <TableCell>{t('inventory.open.history.cameOut')}</TableCell>
            <TableCell align="right">{t('common.labels.quantity')}</TableCell>
            <TableCell align="right">{t('inventory.open.history.costEach')}</TableCell>
            <TableCell>{t('inventory.drawer.lotColumns.location')}</TableCell>
          </TableRow>
        </TableHead>
        <TableBody>
          {opening.outputs.map((o, i) => (
            <TableRow key={i}>
              <TableCell>{o.kind === 'Cards' ? t('inventory.open.form.cardsRow') : o.name}</TableCell>
              <TableCell align="right">{o.quantity}</TableCell>
              <TableCell align="right">{fmt.money(o.unitCost)}</TableCell>
              <TableCell>
                {o.kind === 'Cards'
                  ? t('inventory.open.history.toScan')
                  : (o.locationName ?? t('inventory.lotDialog.none')) + (o.section ? ` ▸ ${o.section}` : '')}
              </TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </TableContainer>
  );
}

/** Undo with a confirmation; refreshes inventory afterwards. */
function useUndo(onUndone?: (o: OpeningDto) => void) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const mutation = useMutation({
    mutationFn: (id: number) => api.openingUndo(id),
    onSuccess: (o) => {
      qc.invalidateQueries({ queryKey: ['inventory-products'] });
      qc.invalidateQueries({ queryKey: ['inventory-lots'] });
      qc.invalidateQueries({ queryKey: ['inventory-valuation'] });
      qc.invalidateQueries({ queryKey: ['open-product'] });
      qc.invalidateQueries({ queryKey: ['openings'] });
      onUndone?.(o);
    },
  });
  return {
    run: (opening: OpeningDto) => {
      const message =
        opening.cards > 0
          ? t('inventory.open.undoConfirmCards', { count: opening.quantity, name: opening.productName })
          : t('inventory.open.undoConfirm', { count: opening.quantity, name: opening.productName });
      if (confirm(message)) mutation.mutate(opening.id);
    },
    isPending: mutation.isPending,
    error: mutation.error,
  };
}

// ── History ──────────────────────────────────────────────────────────────────────────────────────

function HistoryTab() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const navigate = useNavigate();
  const { siteId, multiSite } = useSite();
  const { can } = usePermissions();
  const history = useQuery({
    queryKey: ['openings', siteId ?? null],
    queryFn: () => api.openings(siteId, 100),
  });
  const undo = useUndo();

  if (history.isLoading) return <CircularProgress />;
  if (history.error) return <Alert severity="error">{(history.error as Error).message}</Alert>;
  const rows = history.data ?? [];
  if (rows.length === 0) return <Alert severity="info">{t('inventory.open.history.empty')}</Alert>;

  return (
    <Stack spacing={1}>
      {undo.error && <Alert severity="error">{(undo.error as Error).message}</Alert>}
      <TableContainer component={Paper} variant="outlined">
        <Table size="small">
          <TableHead>
            <TableRow>
              <TableCell>{t('inventory.open.history.when')}</TableCell>
              <TableCell>{t('inventory.open.history.opened')}</TableCell>
              <TableCell align="right">{t('inventory.open.history.cost')}</TableCell>
              <TableCell>{t('inventory.open.history.cameOut')}</TableCell>
              {multiSite && <TableCell>{t('inventory.open.history.site')}</TableCell>}
              <TableCell>{t('inventory.open.history.by')}</TableCell>
              <TableCell align="right" />
            </TableRow>
          </TableHead>
          <TableBody>
            {rows.map((o) => (
              <TableRow key={o.id} hover sx={o.undoneAt ? { opacity: 0.6 } : undefined}>
                <TableCell sx={{ whiteSpace: 'nowrap' }}>{fmt.dateTime(o.openedAt)}</TableCell>
                <TableCell>
                  {o.quantity} × {o.productName}
                  {o.undoneAt && <Chip size="small" label={t('inventory.open.history.undone')} sx={{ ml: 1 }} />}
                  {o.note && (
                    <Typography variant="caption" color="text.secondary" display="block">
                      {o.note}
                    </Typography>
                  )}
                </TableCell>
                <TableCell align="right">{fmt.money(o.totalCost)}</TableCell>
                <TableCell>
                  {o.outputs.map((x, i) => (
                    <Typography key={i} variant="body2">
                      {x.kind === 'Cards'
                        ? t('inventory.open.history.cardsLine', { count: x.quantity, cost: fmt.money(x.unitCost) })
                        : t('inventory.open.history.productLine', {
                            count: x.quantity,
                            name: x.name,
                            cost: fmt.money(x.unitCost),
                          })}
                    </Typography>
                  ))}
                </TableCell>
                {multiSite && <TableCell>{o.siteName}</TableCell>}
                <TableCell>{o.openedByName}</TableCell>
                <TableCell align="right" sx={{ whiteSpace: 'nowrap' }}>
                  {o.cards > 0 && !o.undoneAt && can('scan.commit') && (
                    <Tooltip title={t('inventory.open.done.scanCards')}>
                      <IconButton size="small" onClick={() => navigate(`/scan?opening=${o.id}`)}>
                        <PhotoCameraIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                  )}
                  {o.canUndo && can('inventory.open') && (
                    <Tooltip title={t('inventory.open.undo')}>
                      <IconButton size="small" onClick={() => undo.run(o)} disabled={undo.isPending}>
                        <UndoIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                  )}
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </TableContainer>
    </Stack>
  );
}
