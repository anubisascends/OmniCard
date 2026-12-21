import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  Drawer,
  FormControlLabel,
  IconButton,
  MenuItem,
  Stack,
  Switch,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import { DataGrid, type GridColDef, type GridRowParams } from '@mui/x-data-grid';
import AddIcon from '@mui/icons-material/Add';
import EditIcon from '@mui/icons-material/Edit';
import DeleteIcon from '@mui/icons-material/Delete';
import LinkIcon from '@mui/icons-material/Link';
import LinkOffIcon from '@mui/icons-material/LinkOff';
import TravelExploreIcon from '@mui/icons-material/TravelExplore';
import SellIcon from '@mui/icons-material/Sell';
import PriceChangeIcon from '@mui/icons-material/PriceChange';
import UnarchiveIcon from '@mui/icons-material/Unarchive';
import RemoveCircleOutlineIcon from '@mui/icons-material/RemoveCircleOutline';
import ReportProblemOutlinedIcon from '@mui/icons-material/ReportProblemOutlined';
import { useNavigate } from 'react-router-dom';
import { WriteOffDialog } from '../components/inventory/WriteOffDialog';
import { RepriceDialog } from '../components/pricing/RepriceDialog';
import { ListForSaleDialog, type ListForSaleTarget } from '../components/dialogs/ListForSaleDialog';
import { api, ApiError, type LotFields, type ProductFields } from '../api/client';
import type { InventoryLotDto, ProductDto, SealedCatalogProductDto } from '../api/types';
import { SealedCatalogPicker, SealedCatalogRow } from '../components/inventory/SealedCatalogPicker';
import { LinkToCatalogDialog } from '../components/inventory/LinkToCatalogDialog';
import { usePermissions } from '../context/usePermissions';
import { LocationPickerField } from '../components/LocationPickerField';
import { useGame } from '../context/GameContext';
import { useSite } from '../context/SiteContext';
import { useFormatters } from '../i18n/format';
import { useIsPhone } from '../lib/responsive';
import type { TFunction } from 'i18next';

import { SelectField } from '../components/SelectField';
import { GameSelector } from '../components/GameSelector';
import { PriceHistoryChart } from '../components/prices/PriceHistoryChart';
import { ReorderPointsSection } from '../components/purchasing/ReorderPointsSection';
// Sealed categories (Single is managed in the Collection). Server identifiers — not translated.
const CATEGORIES = ['Case', 'Box', 'Pack', 'Deck', 'Bundle', 'Other'];

function buildColumns(
  t: TFunction,
  fmt: ReturnType<typeof useFormatters>,
): GridColDef<ProductDto>[] {
  return [
    { field: 'name', headerName: t('inventory.columns.product'), flex: 2, minWidth: 160 },
    {
      field: 'category',
      headerName: t('inventory.columns.type'),
      width: 110,
      valueFormatter: (v: string) =>
        v && CATEGORIES.includes(v) ? t(`inventory.categories.${v}`) : v,
    },
    { field: 'setCode', headerName: t('inventory.columns.set'), width: 90 },
    { field: 'totalQuantity', headerName: t('inventory.columns.qty'), width: 80, type: 'number' },
    {
      field: 'lastMarketPrice',
      headerName: t('inventory.columns.market'),
      width: 130,
      align: 'right',
      headerAlign: 'right',
      renderCell: (p) => (
        <Stack direction="row" spacing={0.5} alignItems="center" justifyContent="flex-end" sx={{ height: '100%' }}>
          {p.row.tcgplayerProductId != null && (
            <LinkIcon fontSize="inherit" color="action" titleAccess={t('inventory.linked')} />
          )}
          <span>{fmt.money(p.row.lastMarketPrice)}</span>
        </Stack>
      ),
    },
    {
      field: 'sellPrice',
      headerName: t('inventory.columns.shelfPrice'),
      width: 120,
      align: 'right',
      headerAlign: 'right',
      valueFormatter: (v: number | null) => fmt.money(v),
    },
    { field: 'upc', headerName: t('inventory.columns.upc'), width: 140 },
  ];
}

function Stat({ label, value }: { label: string; value: string }) {
  return (
    <Card sx={{ minWidth: { xs: 'calc(50% - 8px)', sm: 160 }, flex: 1 }}>
      <CardContent sx={{ p: { xs: 1.5, sm: 2 }, '&:last-child': { pb: { xs: 1.5, sm: 3 } } }}>
        <Typography variant="overline" color="text.secondary">
          {label}
        </Typography>
        <Typography variant="h5">{value}</Typography>
      </CardContent>
    </Card>
  );
}

/** The product that already is an item (same catalog product or barcode), from a 409 on save. */
interface DuplicateProduct {
  duplicateProductId: number;
  duplicateName: string;
  duplicateGame: string;
}

export function ProductDialog({
  open,
  initial,
  defaultGame,
  onClose,
  onSaved,
  onOpenExisting,
}: {
  open: boolean;
  initial: ProductDto | null;
  defaultGame: string;
  onClose: () => void;
  /** After a save: the product as saved (so the page can show it, even when a filter hides it). */
  onSaved?: (product: { id: number; name: string; game: string }) => void;
  /** The user chose to open the product that already is this item. */
  onOpenExisting?: (product: { id: number; name: string; game: string }) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const departments = useQuery({ queryKey: ['departments'], queryFn: () => api.departments(), enabled: open });
  const [fields, setFields] = useState<ProductFields>({
    game: defaultGame,
    category: 'Box',
    name: '',
    departmentId: null,
  });
  const [picking, setPicking] = useState(false);
  // The catalog product picked in this dialog (for its picture and price); an already linked product
  // shows its own stored picture and price until another is picked.
  const [picked, setPicked] = useState<SealedCatalogProductDto | null>(null);

  // Start fresh each time the dialog opens (a new one starts empty, not with the last one's fields).
  const [wasOpen, setWasOpen] = useState(false);
  if (open !== wasOpen) setWasOpen(open);
  if (open && !wasOpen) {
    setFields(
      initial
        ? {
            game: initial.game,
            category: CATEGORIES.includes(initial.category) ? initial.category : 'Other',
            name: initial.name,
            setName: initial.setName ?? '',
            setCode: initial.setCode ?? '',
            upc: initial.upc ?? '',
            lastMarketPrice: initial.lastMarketPrice ?? null,
            tcgplayerProductId: initial.tcgplayerProductId ?? null,
            sellPrice: initial.sellPrice ?? null,
            sellPriceLocked: initial.sellPriceLocked ?? false,
            departmentId: initial.departmentId ?? null,
          }
        : { game: defaultGame, category: 'Box', name: '', departmentId: null },
    );
    setPicked(null);
  }

  // Picking a catalog product links it: a new product takes its name and type too; set details and
  // barcode fill only what's blank (the server does the same).
  // A scanned barcode is the one on the box in hand, so it beats the catalog's (TCGplayer may list another
  // printing's barcode, or none).
  const applyPick = (p: SealedCatalogProductDto, scannedUpc?: string) => {
    setPicked(p);
    setFields((f) => ({
      ...f,
      game: p.game,
      tcgplayerProductId: p.productId,
      name: initial && f.name.trim() ? f.name : p.name,
      category: initial ? f.category : CATEGORIES.includes(p.category) ? p.category : 'Other',
      setName: f.setName?.trim() ? f.setName : p.setName,
      setCode: f.setCode?.trim() ? f.setCode : p.setCode,
      upc: scannedUpc ?? (f.upc?.trim() ? f.upc : (p.upc ?? '')),
      lastMarketPrice: p.marketPrice ?? f.lastMarketPrice,
    }));
  };
  const linked = fields.tcgplayerProductId != null;
  // A product without a department sells under its category's (sealed product: TCG Sealed).
  const defaultDepartment = departments.data?.find((d) => d.systemKey === (fields.category === 'Single' ? 'tcg_singles' : 'tcg_sealed'));
  const linkedPrice = picked ? picked.marketPrice : initial?.lastMarketPrice;
  const linkedUpdated = picked ? picked.priceUpdatedAt : initial?.priceUpdatedAt;

  const save = useMutation({
    mutationFn: async () => {
      if (initial) {
        await api.inventoryProductUpdate(initial.id, fields);
        return { id: initial.id, name: fields.name.trim(), game: fields.game };
      }
      const created = await api.inventoryProductCreate(fields);
      return { id: created.id, name: created.name, game: created.game };
    },
    onSuccess: (saved) => {
      qc.invalidateQueries({ queryKey: ['inventory-products'] });
      qc.invalidateQueries({ queryKey: ['inventory-valuation'] });
      onClose();
      onSaved?.(saved);
    },
  });
  const duplicate =
    save.error instanceof ApiError && save.error.status === 409
      ? ((save.error.body as DuplicateProduct | undefined) ?? null)
      : null;

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>
        {initial ? t('inventory.productDialog.editTitle') : t('inventory.productDialog.newTitle')}
      </DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          {linked ? (
            <Alert
              severity="success"
              icon={<LinkIcon />}
              action={
                <Stack direction="row" spacing={0.5}>
                  <Button size="small" color="inherit" onClick={() => setPicking(true)}>
                    {t('inventory.productDialog.change')}
                  </Button>
                  <Button
                    size="small"
                    color="inherit"
                    startIcon={<LinkOffIcon />}
                    onClick={() => {
                      setPicked(null);
                      setFields((f) => ({ ...f, tcgplayerProductId: null }));
                    }}
                  >
                    {t('inventory.productDialog.unlink')}
                  </Button>
                </Stack>
              }
            >
              {picked ? (
                <SealedCatalogRow product={picked} />
              ) : (
                <Typography variant="body2">{t('inventory.productDialog.linkedToCatalog')}</Typography>
              )}
            </Alert>
          ) : (
            <Button
              variant="outlined"
              startIcon={<TravelExploreIcon />}
              onClick={() => setPicking(true)}
              sx={{ alignSelf: 'flex-start' }}
            >
              {t('inventory.productDialog.findInCatalog')}
            </Button>
          )}
          <TextField
            label={t('common.labels.name')}
            required
            value={fields.name}
            onChange={(e) => setFields((f) => ({ ...f, name: e.target.value }))}
            autoFocus
          />
          <Stack direction="row" spacing={2}>
            <GameSelector
              label={t('common.labels.game')}
              value={fields.game}
              onChange={(v) => setFields((f) => ({ ...f, game: v }))}
              fullWidth
            />
            <SelectField
              label={t('common.labels.type')}
              value={fields.category}
              onChange={(e) => setFields((f) => ({ ...f, category: e.target.value }))}
              sx={{ minWidth: 120 }}
            >
              {CATEGORIES.map((c) => (
                <MenuItem key={c} value={c}>
                  {t(`inventory.categories.${c}`)}
                </MenuItem>
              ))}
            </SelectField>
          </Stack>
          <SelectField
            label={t('inventory.productDialog.department')}
            value={fields.departmentId ?? ''}
            onChange={(e) =>
              setFields((f) => ({ ...f, departmentId: e.target.value === '' || e.target.value == null ? null : Number(e.target.value) }))
            }
            helperText={t('inventory.productDialog.departmentHelp')}
            fullWidth
          >
            <MenuItem value="">
              {t('inventory.productDialog.departmentDefault', { name: defaultDepartment?.name ?? '' })}
            </MenuItem>
            {(departments.data ?? [])
              .filter((d) => d.isActive || d.id === fields.departmentId)
              .map((d) => (
                <MenuItem key={d.id} value={d.id}>
                  {d.isActive ? d.name : t('inventory.productDialog.departmentArchived', { name: d.name })}
                </MenuItem>
              ))}
          </SelectField>
          <Stack direction="row" spacing={2}>
            <TextField
              label={t('inventory.productDialog.setName')}
              value={fields.setName ?? ''}
              onChange={(e) => setFields((f) => ({ ...f, setName: e.target.value }))}
              fullWidth
            />
            <TextField
              label={t('inventory.productDialog.setCode')}
              value={fields.setCode ?? ''}
              onChange={(e) => setFields((f) => ({ ...f, setCode: e.target.value }))}
              sx={{ width: 120 }}
            />
          </Stack>
          <Stack direction="row" spacing={2}>
            <TextField
              label={t('inventory.productDialog.upc')}
              value={fields.upc ?? ''}
              onChange={(e) => setFields((f) => ({ ...f, upc: e.target.value }))}
              fullWidth
            />
            {linked ? (
              <TextField
                label={t('common.labels.marketPrice')}
                value={linkedPrice != null ? fmt.money(linkedPrice) : ''}
                helperText={
                  linkedUpdated
                    ? t('inventory.productDialog.fromCatalogOn', { date: fmt.date(linkedUpdated) })
                    : t('inventory.productDialog.fromCatalog')
                }
                slotProps={{ input: { readOnly: true } }}
                sx={{ width: 160 }}
              />
            ) : (
              <TextField
                label={t('common.labels.marketPrice')}
                type="number"
                value={fields.lastMarketPrice ?? ''}
                onChange={(e) =>
                  setFields((f) => ({
                    ...f,
                    lastMarketPrice: e.target.value === '' ? null : Number(e.target.value),
                  }))
                }
                sx={{ width: 160 }}
              />
            )}
          </Stack>
          <TextField
            label={t('inventory.productDialog.shelfPrice')}
            type="number"
            value={fields.sellPrice ?? ''}
            onChange={(e) =>
              // A shelf price typed in is kept by reprices.
              setFields((f) => ({
                ...f,
                sellPrice: e.target.value === '' ? null : Number(e.target.value),
                sellPriceLocked: e.target.value !== '',
              }))
            }
            helperText={t('inventory.productDialog.shelfPriceHelp')}
            slotProps={{ htmlInput: { min: 0, step: 0.01 } }}
          />
          {fields.sellPrice != null && (
            <Tooltip describeChild title={t('sales.pricing.lockHint')}>
              <FormControlLabel
                control={
                  <Switch
                    checked={!!fields.sellPriceLocked}
                    onChange={(e) => setFields((f) => ({ ...f, sellPriceLocked: e.target.checked }))}
                  />
                }
                label={t('sales.pricing.lockShelfPrice')}
              />
            </Tooltip>
          )}
          {duplicate?.duplicateProductId ? (
            <Alert
              severity="warning"
              action={
                onOpenExisting && (
                  <Button
                    color="inherit"
                    size="small"
                    onClick={() => {
                      onClose();
                      onOpenExisting({
                        id: duplicate.duplicateProductId,
                        name: duplicate.duplicateName,
                        game: duplicate.duplicateGame,
                      });
                    }}
                  >
                    {t('inventory.productDialog.openExisting')}
                  </Button>
                )
              }
            >
              {(save.error as Error).message}
            </Alert>
          ) : (
            save.error && (
              <Typography color="error" variant="body2">
                {(save.error as Error).message}
              </Typography>
            )
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button
          variant="contained"
          disabled={!fields.name.trim() || save.isPending}
          onClick={() => save.mutate()}
        >
          {save.isPending ? t('common.states.saving') : t('common.actions.save')}
        </Button>
      </DialogActions>
      <SealedCatalogPicker
        open={picking}
        game={fields.game}
        initialQuery={fields.upc?.trim() || (initial ? fields.name : '')}
        onClose={() => setPicking(false)}
        onPick={applyPick}
      />
    </Dialog>
  );
}

function LotDialog({
  open,
  productId,
  initial,
  onClose,
}: {
  open: boolean;
  productId: number;
  initial: InventoryLotDto | null;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const [fields, setFields] = useState<LotFields>({ quantity: 1 });

  // Start fresh each time the dialog opens (a new one starts empty, not with the last one's fields).
  const [wasOpen, setWasOpen] = useState(false);
  if (open !== wasOpen) setWasOpen(open);
  if (open && !wasOpen) {
    setFields(
      initial
        ? {
            quantity: initial.quantity,
            unitCost: initial.unitCost ?? null,
            locationId: initial.locationId ?? null,
            source: initial.source ?? '',
          }
        : { quantity: 1 },
    );
  }

  const save = useMutation({
    mutationFn: async () => {
      if (initial) await api.inventoryUpdateLot(initial.id, fields);
      else await api.inventoryAddLot(productId, fields);
    },
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['inventory-lots', productId] });
      qc.invalidateQueries({ queryKey: ['inventory-products'] });
      qc.invalidateQueries({ queryKey: ['inventory-valuation'] });
      onClose();
    },
  });

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>
        {initial ? t('inventory.lotDialog.editTitle') : t('inventory.lotDialog.addTitle')}
      </DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <TextField
            label={t('common.labels.quantity')}
            type="number"
            value={fields.quantity}
            onChange={(e) => setFields((f) => ({ ...f, quantity: Number(e.target.value) }))}
            autoFocus
          />
          <TextField
            label={t('inventory.lotDialog.unitCost')}
            type="number"
            value={fields.unitCost ?? ''}
            onChange={(e) =>
              setFields((f) => ({ ...f, unitCost: e.target.value === '' ? null : Number(e.target.value) }))
            }
          />
          <LocationPickerField
            label={t('inventory.lotDialog.locationOptional')}
            value={fields.locationId ?? null}
            onChange={(locationId) => setFields((f) => ({ ...f, locationId }))}
            clearable
            emptyText={t('inventory.lotDialog.none')}
            includeReadOnly
          />
          <TextField
            label={t('inventory.lotDialog.sourceOptional')}
            value={fields.source ?? ''}
            onChange={(e) => setFields((f) => ({ ...f, source: e.target.value }))}
          />
          {save.error && (
            <Typography color="error" variant="body2">
              {(save.error as Error).message}
            </Typography>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button
          variant="contained"
          disabled={fields.quantity < 1 || save.isPending}
          onClick={() => save.mutate()}
        >
          {save.isPending ? t('common.states.saving') : t('common.actions.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

function ProductDrawer({
  product,
  onClose,
  onReveal,
}: {
  product: ProductDto;
  onClose: () => void;
  /** Show a product (after an edit moves it to another game, or to open a duplicate). */
  onReveal: (product: { id: number; name: string; game: string }) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { game } = useGame();
  const { siteId, multiSite } = useSite();
  const { can, canAny } = usePermissions();
  const lots = useQuery({
    queryKey: ['inventory-lots', product.id, siteId ?? null],
    queryFn: () => api.inventoryLots(product.id, siteId),
  });
  const [listing, setListing] = useState<ListForSaleTarget | null>(null);
  const [writeOffLot, setWriteOffLot] = useState<{ id: number; mode: 'all' | 'shrinkage' } | null>(null);
  const navigate = useNavigate();
  const [editingProduct, setEditingProduct] = useState(false);
  const [lotDialog, setLotDialog] = useState<{ open: boolean; lot: InventoryLotDto | null }>({
    open: false,
    lot: null,
  });

  const delProduct = useMutation({
    mutationFn: () => api.inventoryProductDelete(product.id),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['inventory-products'] });
      qc.invalidateQueries({ queryKey: ['inventory-valuation'] });
      onClose();
    },
  });
  const delLot = useMutation({
    mutationFn: (lotId: number) => api.inventoryDeleteLot(lotId),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['inventory-lots', product.id] });
      qc.invalidateQueries({ queryKey: ['inventory-products'] });
      qc.invalidateQueries({ queryKey: ['inventory-valuation'] });
    },
  });

  return (
    <Drawer anchor="right" open onClose={onClose}>
      <Box sx={{ width: { xs: '100vw', sm: 400 }, maxWidth: '100vw', p: 2, boxSizing: 'border-box' }}>
        <Stack direction="row" alignItems="center" spacing={1}>
          <Typography variant="h6" sx={{ flexGrow: 1 }}>
            {product.name}
          </Typography>
          <IconButton onClick={() => setEditingProduct(true)} title={t('inventory.drawer.editProduct')}>
            <EditIcon />
          </IconButton>
          <IconButton
            onClick={() => {
              if (confirm(t('inventory.drawer.confirmDeleteProduct', { name: product.name })))
                delProduct.mutate();
            }}
            title={t('inventory.drawer.deleteProduct')}
          >
            <DeleteIcon />
          </IconButton>
        </Stack>
        {(delProduct.error || delLot.error) && (
          <Alert severity="error" sx={{ mt: 1 }}>
            {((delProduct.error ?? delLot.error) as Error).message}
          </Alert>
        )}
        <Stack direction="row" spacing={2} alignItems="flex-start" sx={{ mt: 1 }}>
          {product.imageUri && (
            <Box
              component="img"
              src={product.imageUri}
              alt=""
              sx={{ width: 96, maxHeight: 120, objectFit: 'contain', borderRadius: 1, flexShrink: 0 }}
            />
          )}
          <Box sx={{ minWidth: 0 }}>
            <Typography variant="body2" color="text.secondary">
              {product.game} · {t(`inventory.categories.${product.category}`, { defaultValue: product.category })}
              {product.setCode ? ` · ${product.setCode}` : ''}
            </Typography>
            <Typography variant="body2">
              {t('inventory.drawer.market', { price: fmt.money(product.lastMarketPrice) })}
            </Typography>
            {product.sellPrice != null && (
              <Typography variant="body2">
                {t('inventory.drawer.shelfPrice', { price: fmt.money(product.sellPrice) })}
              </Typography>
            )}
            <Typography variant="caption" color="text.secondary" component="div">
              {product.tcgplayerProductId != null
                ? product.priceUpdatedAt
                  ? t('inventory.drawer.linkedUpdated', { date: fmt.date(product.priceUpdatedAt) })
                  : t('inventory.drawer.linked')
                : t('inventory.drawer.notLinked')}
            </Typography>
          </Box>
        </Stack>
        {product.tcgplayerProductId != null && (
          <Box sx={{ mt: 2 }}>
            <Typography variant="subtitle2">{t('collection.prices.title')}</Typography>
            <PriceHistoryChart target={{ productId: product.id }} height={180} />
          </Box>
        )}
        {product.category !== 'Single' && canAny('purchasing.view', 'purchasing.manage') && (
          <>
            <Divider sx={{ my: 2 }} />
            <ReorderPointsSection productId={product.id} />
          </>
        )}

        <Divider sx={{ my: 2 }} />

        <Stack direction="row" alignItems="center" sx={{ mb: 1 }}>
          <Typography variant="subtitle1" sx={{ flexGrow: 1 }}>
            {t('inventory.drawer.lots')}
          </Typography>
          <Button size="small" startIcon={<AddIcon />} onClick={() => setLotDialog({ open: true, lot: null })}>
            {t('inventory.drawer.addLot')}
          </Button>
        </Stack>

        {lots.isLoading || !lots.data ? (
          <CircularProgress size={24} />
        ) : lots.data.length === 0 ? (
          <Typography variant="body2" color="text.secondary">
            {t('inventory.drawer.noLots')}
          </Typography>
        ) : (
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell align="right">{t('inventory.drawer.lotColumns.qty')}</TableCell>
                <TableCell align="right">{t('inventory.drawer.lotColumns.cost')}</TableCell>
                <TableCell>{t('inventory.drawer.lotColumns.location')}</TableCell>
                <TableCell>{t('inventory.drawer.lotColumns.source')}</TableCell>
                <TableCell align="right"></TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {lots.data.map((lot) => (
                <TableRow key={lot.id} hover>
                  <TableCell align="right">{lot.quantity}</TableCell>
                  <TableCell align="right">{fmt.money(lot.unitCost)}</TableCell>
                  <TableCell>
                    {lot.locationName ?? t('inventory.lotDialog.none')}
                    {multiSite && lot.siteName && (
                      <Typography variant="caption" color="text.secondary" display="block">
                        {lot.siteName}
                      </Typography>
                    )}
                  </TableCell>
                  <TableCell>
                    {lot.source}
                    {lot.listingStatus && (
                      <Chip
                        size="small"
                        color="info"
                        sx={{ ml: lot.source ? 1 : 0 }}
                        label={t('inventory.drawer.listedChip', {
                          channel: t(`common.channels.${lot.listingChannel}`, lot.listingChannel ?? ''),
                          count: lot.listedQuantity ?? 0,
                          price: fmt.money(lot.listedPrice ?? 0),
                        })}
                      />
                    )}
                  </TableCell>
                  <TableCell align="right">
                    {!lot.listingStatus && can('sales.listings.create') && (
                      <Tooltip title={t('inventory.drawer.listForSale')}>
                        <IconButton
                          size="small"
                          aria-label={t('inventory.drawer.listForSale')}
                          onClick={() =>
                            setListing({
                              lotId: lot.id,
                              name: product.name,
                              quantity: lot.quantity,
                              marketPrice: product.sellPrice ?? product.lastMarketPrice ?? 0,
                              sealed: product.category !== 'Single',
                            })
                          }
                        >
                          <SellIcon fontSize="small" />
                        </IconButton>
                      </Tooltip>
                    )}
                    {product.category !== 'Single' && can('inventory.open') && (
                      <Tooltip title={t('inventory.drawer.openLot')}>
                        <IconButton
                          size="small"
                          aria-label={t('inventory.drawer.openLot')}
                          onClick={() => navigate(`/open-product/open?product=${product.id}&lot=${lot.id}`)}
                        >
                          <UnarchiveIcon fontSize="small" />
                        </IconButton>
                      </Tooltip>
                    )}
                    {can('inventory.writeoff') && (
                      <Tooltip title={t('inventory.drawer.writeOff')}>
                        <IconButton
                          size="small"
                          aria-label={t('inventory.drawer.writeOff')}
                          onClick={() => setWriteOffLot({ id: lot.id, mode: 'all' })}
                        >
                          <RemoveCircleOutlineIcon fontSize="small" />
                        </IconButton>
                      </Tooltip>
                    )}
                    {can('inventory.writeoff') && (
                      <Tooltip title={t('inventory.drawer.recordShrinkage')}>
                        <IconButton
                          size="small"
                          aria-label={t('inventory.drawer.recordShrinkage')}
                          onClick={() => setWriteOffLot({ id: lot.id, mode: 'shrinkage' })}
                        >
                          <ReportProblemOutlinedIcon fontSize="small" />
                        </IconButton>
                      </Tooltip>
                    )}
                    <IconButton size="small" onClick={() => setLotDialog({ open: true, lot })}>
                      <EditIcon fontSize="small" />
                    </IconButton>
                    <IconButton
                      size="small"
                      onClick={() => {
                        if (confirm(t('inventory.drawer.confirmDeleteLot'))) delLot.mutate(lot.id);
                      }}
                    >
                      <DeleteIcon fontSize="small" />
                    </IconButton>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
      </Box>

      <ProductDialog
        open={editingProduct}
        initial={product}
        defaultGame={game ?? product.game}
        onClose={() => setEditingProduct(false)}
        onSaved={onReveal}
        onOpenExisting={onReveal}
      />
      <LotDialog
        open={lotDialog.open}
        productId={product.id}
        initial={lotDialog.lot}
        onClose={() => setLotDialog({ open: false, lot: null })}
      />
      <ListForSaleDialog target={listing} onClose={() => setListing(null)} />
      <WriteOffDialog
        lotId={writeOffLot?.id ?? null}
        mode={writeOffLot?.mode ?? 'all'}
        onClose={() => setWriteOffLot(null)}
        onDone={() => {
          qc.invalidateQueries({ queryKey: ['inventory-lots', product.id] });
          qc.invalidateQueries({ queryKey: ['inventory-products'] });
          qc.invalidateQueries({ queryKey: ['inventory-valuation'] });
        }}
      />
    </Drawer>
  );
}

export function InventoryPage() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { game, setGame } = useGame();
  const { siteId } = useSite();
  const games = useQuery({ queryKey: ['games'], queryFn: api.games });
  const products = useQuery({
    queryKey: ['inventory-products', game, siteId ?? null],
    queryFn: () => api.inventoryProducts(game, undefined, siteId),
  });
  const valuation = useQuery({
    queryKey: ['inventory-valuation', siteId ?? null],
    queryFn: () => api.inventoryValuation(siteId),
  });
  const [selectedId, setSelectedId] = useState<number | null>(null);
  const [creating, setCreating] = useState(false);
  const [linking, setLinking] = useState(false);
  const [repricing, setRepricing] = useState(false);
  const isPhone = useIsPhone();
  const { can } = usePermissions();
  const navigatePage = useNavigate();
  // The drawer follows the list, so a save or link shows at once.
  const selected = products.data?.find((p) => p.id === selectedId) ?? null;
  // A product just saved (or opened as a duplicate) that the game filter hides: say so and offer to show it.
  const [hidden, setHidden] = useState<{ id: number; name: string; game: string } | null>(null);
  const reveal = (p: { id: number; name: string; game: string }) => {
    setSelectedId(p.id);
    setHidden(game && p.game !== game ? p : null);
  };
  const hiddenStillHidden = hidden != null && game != null && hidden.game !== game;

  return (
    <Stack spacing={2} sx={{ height: { xs: 'auto', sm: 'calc(100vh - 120px)' } }}>
      <Stack direction="row" alignItems="center" spacing={1} flexWrap="wrap" useFlexGap>
        <Typography variant="h4" sx={{ flexGrow: 1 }}>
          {t('inventory.title')}
        </Typography>
        {can('inventory.open') && (
          <Button variant="outlined" startIcon={<UnarchiveIcon />} onClick={() => navigatePage('/open-product/open')}>
            {t('inventory.openProduct')}
          </Button>
        )}
        {can('inventory.edit') && (
          <Button variant="outlined" startIcon={<LinkIcon />} onClick={() => setLinking(true)}>
            {t('inventory.linkToCatalog')}
          </Button>
        )}
        {can('inventory.edit') && can('sales.pricing.manage') && (
          <Button variant="outlined" startIcon={<PriceChangeIcon />} onClick={() => setRepricing(true)}>
            {t('sales.pricing.reprice.button')}
          </Button>
        )}
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setCreating(true)}>
          {t('inventory.newProduct')}
        </Button>
      </Stack>
      <Stack direction="row" spacing={2} flexWrap="wrap" useFlexGap>
        <Stat
          label={t('inventory.stats.totalUnits')}
          value={valuation.data ? fmt.number(valuation.data.totalUnits) : '…'}
        />
        <Stat
          label={t('inventory.stats.cost')}
          value={valuation.data ? fmt.money(valuation.data.totalCost) : '…'}
        />
        <Stat
          label={t('inventory.stats.market')}
          value={valuation.data ? fmt.money(valuation.data.totalMarket) : '…'}
        />
      </Stack>
      {hiddenStillHidden && (
        <Alert
          severity="info"
          onClose={() => setHidden(null)}
          action={
            <Button color="inherit" size="small" onClick={() => setGame(hidden.game)}>
              {t('inventory.hiddenByFilter.show', {
                game: games.data?.find((g) => g.id === hidden.game)?.displayName ?? hidden.game,
              })}
            </Button>
          }
        >
          {t('inventory.hiddenByFilter.message', {
            name: hidden.name,
            game: games.data?.find((g) => g.id === hidden.game)?.displayName ?? hidden.game,
          })}
        </Alert>
      )}
      <Box sx={{ flexGrow: 1 }}>
        {products.isLoading || !products.data ? (
          <CircularProgress />
        ) : (
          <DataGrid
            rows={products.data}
            columns={buildColumns(t, fmt)}
            density="compact"
            // Phone: the page scrolls, so the grid takes its rows' height; type, set and UPC make room for the name.
            autoHeight={isPhone}
            disableColumnMenu={isPhone}
            columnVisibilityModel={
              isPhone ? { category: false, setCode: false, upc: false, sellPrice: false } : undefined
            }
            disableRowSelectionOnClick
            onRowClick={(p: GridRowParams<ProductDto>) => setSelectedId(p.row.id)}
            sx={{ '& .MuiDataGrid-row': { cursor: 'pointer' } }}
          />
        )}
      </Box>

      {selected && <ProductDrawer product={selected} onClose={() => setSelectedId(null)} onReveal={reveal} />}
      <LinkToCatalogDialog open={linking} game={game} onClose={() => setLinking(false)} />
      <RepriceDialog open={repricing} onClose={() => setRepricing(false)} mode="products" game={game} siteId={siteId} />
      <ProductDialog
        open={creating}
        initial={null}
        defaultGame={game ?? 'Mtg'}
        onClose={() => setCreating(false)}
        onSaved={reveal}
        onOpenExisting={reveal}
      />
    </Stack>
  );
}
