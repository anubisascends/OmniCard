import { useDeferredValue, useState, useEffect } from 'react';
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
  Divider,
  Drawer,
  FormControlLabel,
  IconButton,
  InputAdornment,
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
import SellIcon from '@mui/icons-material/Sell';
import SearchIcon from '@mui/icons-material/Search';
import PriceChangeIcon from '@mui/icons-material/PriceChange';
import UnarchiveIcon from '@mui/icons-material/Unarchive';
import QrCodeScannerIcon from '@mui/icons-material/QrCodeScanner';
import SyncAltIcon from '@mui/icons-material/SyncAlt';
import RemoveCircleOutlineIcon from '@mui/icons-material/RemoveCircleOutline';
import ReportProblemOutlinedIcon from '@mui/icons-material/ReportProblemOutlined';
import { useNavigate, useSearchParams } from 'react-router-dom';
import type { TFunction } from 'i18next';
import { WriteOffDialog } from '../components/inventory/WriteOffDialog';
import { RepriceDialog } from '../components/pricing/RepriceDialog';
import HubIcon from '@mui/icons-material/Hub';
import { CardNexusChip } from '../components/cardnexus/CardNexusChip';
import { CardNexusListDialog } from '../components/cardnexus/CardNexusListDialog';
import { useCardNexusConnected } from '../components/cardnexus/useCardNexus';
import { ListForSaleDialog, type ListForSaleTarget } from '../components/dialogs/ListForSaleDialog';
import { api } from '../api/client';
import type { InventoryLotDto, ProductDto } from '../api/types';
import { LinkToCatalogDialog } from '../components/inventory/LinkToCatalogDialog';
import { ProductDialog, type SavedProduct } from '../components/inventory/ProductDialog';
import { LotDialog } from '../components/inventory/LotDialog';
import { TransferDialog } from '../components/inventory/transfers/TransferDialog';
import { TransfersSection } from '../components/inventory/transfers/TransfersSection';
import { InTransitIndicator, useCanTransfer } from '../components/inventory/transfers/transferParts';
import { ReceivePanel } from '../components/inventory/ReceivePanel';
import { useEdition } from '../context/useEdition';
import { usePermissions } from '../context/usePermissions';
import { useGame } from '../context/GameContext';
import { useSite } from '../context/SiteContext';
import { useFormatters } from '../i18n/format';
import { useIsPhone } from '../lib/responsive';
import { SelectField } from '../components/SelectField';
import { GameSelector } from '../components/GameSelector';
import { PriceHistoryChart } from '../components/prices/PriceHistoryChart';
import { ReorderPointsSection } from '../components/purchasing/ReorderPointsSection';
import { INVENTORY_SECTIONS } from '../components/nav/navConfig';
import { useSectionRoute } from '../components/nav/useSectionRoute';
import { CATEGORIES, NO_GAME, RETAIL_CATEGORIES, isSealedTcg } from '../lib/inventoryModel';

// Kept for the pages that import the product editor from here.
export { ProductDialog } from '../components/inventory/ProductDialog';

type GameNames = Map<string, string>;

function buildColumns(t: TFunction, fmt: ReturnType<typeof useFormatters>, games: GameNames): GridColDef<ProductDto>[] {
  return [
    { field: 'name', headerName: t('inventory.columns.product'), flex: 2, minWidth: 160 },
    {
      field: 'retailCategory',
      headerName: t('inventory.columns.category'),
      width: 150,
      valueFormatter: (v: string) => (v ? t(`inventory.retailCategories.${v}`, { defaultValue: v }) : ''),
    },
    {
      field: 'game',
      headerName: t('common.labels.game'),
      width: 130,
      valueGetter: (v: string | null) => (v ? (games.get(v) ?? v) : t('inventory.noGameShort')),
    },
    {
      field: 'category',
      headerName: t('inventory.columns.type'),
      width: 100,
      valueGetter: (v: string, row) =>
        isSealedTcg(row.retailCategory) && v && CATEGORIES.includes(v as (typeof CATEGORIES)[number])
          ? t(`inventory.categories.${v}`)
          : '',
    },
    { field: 'brand', headerName: t('inventory.columns.brand'), width: 130 },
    { field: 'setCode', headerName: t('inventory.columns.set'), width: 80 },
    { field: 'totalQuantity', headerName: t('inventory.columns.qty'), width: 80, type: 'number' },
    {
      field: 'lastMarketPrice',
      headerName: t('inventory.columns.market'),
      width: 120,
      align: 'right',
      headerAlign: 'right',
      renderCell: (p) => (
        <Stack direction="row" spacing={0.5} alignItems="center" justifyContent="flex-end" sx={{ height: '100%' }}>
          {p.row.tcgplayerProductId != null && <LinkIcon fontSize="inherit" color="action" titleAccess={t('inventory.linked')} />}
          <span>{fmt.money(p.row.lastMarketPrice)}</span>
        </Stack>
      ),
    },
    {
      field: 'sellPrice',
      headerName: t('inventory.columns.shelfPrice'),
      width: 110,
      align: 'right',
      headerAlign: 'right',
      valueFormatter: (v: number | null) => fmt.money(v),
    },
    { field: 'upc', headerName: t('inventory.columns.upc'), width: 140 },
    { field: 'sku', headerName: t('inventory.columns.sku'), width: 110 },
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

function ProductDrawer({
  product,
  games,
  onClose,
  onReveal,
}: {
  product: ProductDto;
  games: GameNames;
  onClose: () => void;
  /** Show a product (after an edit moves it out of the filter, or to open a duplicate). */
  onReveal: (product: SavedProduct) => void;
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
  const cardNexus = useCardNexusConnected(siteId);
  const [cardNexusLot, setCardNexusLot] = useState<number | null>(null);
  const canTransfer = useCanTransfer();
  const [transferLot, setTransferLot] = useState<number | null>(null);
  const [writeOffLot, setWriteOffLot] = useState<{ id: number; mode: 'all' | 'shrinkage' } | null>(null);
  const navigate = useNavigate();
  const [editingProduct, setEditingProduct] = useState(false);
  const [lotDialog, setLotDialog] = useState<{ open: boolean; lot: InventoryLotDto | null }>({ open: false, lot: null });
  const sealed = isSealedTcg(product.retailCategory);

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

  const facts = [
    product.game ? (games.get(product.game) ?? product.game) : t('inventory.noGameShort'),
    t(`inventory.retailCategories.${product.retailCategory}`, { defaultValue: product.retailCategory }),
    sealed ? t(`inventory.categories.${product.category}`, { defaultValue: product.category }) : null,
    product.setCode,
    product.brand,
  ].filter(Boolean);
  const codes = [
    product.upc ? t('inventory.drawer.upc', { code: product.upc }) : null,
    ...product.alternateBarcodes.map((c) => t('inventory.drawer.alternate', { code: c })),
    product.sku ? t('inventory.drawer.sku', { code: product.sku }) : null,
  ].filter(Boolean);

  return (
    <Drawer anchor="right" open onClose={onClose}>
      <Box sx={{ width: { xs: '100vw', sm: 420 }, maxWidth: '100vw', p: 2, boxSizing: 'border-box' }}>
        <Stack direction="row" alignItems="center" spacing={1}>
          <Typography variant="h6" sx={{ flexGrow: 1 }}>
            {product.name}
          </Typography>
          <IconButton onClick={() => setEditingProduct(true)} title={t('inventory.drawer.editProduct')}>
            <EditIcon />
          </IconButton>
          <IconButton
            onClick={() => {
              if (confirm(t('inventory.drawer.confirmDeleteProduct', { name: product.name }))) delProduct.mutate();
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
              {facts.join(' · ')}
            </Typography>
            {codes.length > 0 && (
              <Typography variant="body2" color="text.secondary" sx={{ wordBreak: 'break-all' }}>
                {codes.join(' · ')}
              </Typography>
            )}
            {product.lastMarketPrice != null && (
              <Typography variant="body2">{t('inventory.drawer.market', { price: fmt.money(product.lastMarketPrice) })}</Typography>
            )}
            {product.sellPrice != null && (
              <Typography variant="body2">{t('inventory.drawer.shelfPrice', { price: fmt.money(product.sellPrice) })}</Typography>
            )}
            {!product.isTaxable && <Chip size="small" sx={{ mt: 0.5 }} label={t('inventory.drawer.notTaxable')} />}
            {sealed && (
              <Typography variant="caption" color="text.secondary" component="div">
                {product.tcgplayerProductId != null
                  ? product.priceUpdatedAt
                    ? t('inventory.drawer.linkedUpdated', { date: fmt.date(product.priceUpdatedAt) })
                    : t('inventory.drawer.linked')
                  : t('inventory.drawer.notLinked')}
              </Typography>
            )}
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

        <Box sx={{ mb: 1 }}>
          <InTransitIndicator productId={product.id} />
        </Box>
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
                    {lot.acquisitionDate && (
                      <Typography variant="caption" color="text.secondary" display="block">
                        {t('inventory.drawer.received', { date: fmt.date(lot.acquisitionDate) })}
                      </Typography>
                    )}
                    {lot.note && (
                      <Typography variant="caption" color="text.secondary" display="block">
                        {lot.note}
                      </Typography>
                    )}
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
                    <CardNexusChip status={lot.cardNexusStatus} />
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
                    {cardNexus && can('sales.listings.create') && (
                      <Tooltip title={t(lot.cardNexusStatus ? 'sales.cardNexus.change' : 'sales.cardNexus.list')}>
                        <IconButton
                          size="small"
                          aria-label={t(lot.cardNexusStatus ? 'sales.cardNexus.change' : 'sales.cardNexus.list')}
                          onClick={() => setCardNexusLot(lot.id)}
                        >
                          <HubIcon fontSize="small" />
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
                    {canTransfer && (
                      <Tooltip title={t('inventory.transfers.sendLot')}>
                        <IconButton size="small" aria-label={t('inventory.transfers.sendLot')} onClick={() => setTransferLot(lot.id)}>
                          <SyncAltIcon fontSize="small" />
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
                    <IconButton size="small" aria-label={t('inventory.lotDialog.editTitle')} onClick={() => setLotDialog({ open: true, lot })}>
                      <EditIcon fontSize="small" />
                    </IconButton>
                    <IconButton
                      size="small"
                      aria-label={t('inventory.drawer.deleteLot')}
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
        product={product}
        initial={lotDialog.lot}
        onClose={() => setLotDialog({ open: false, lot: null })}
      />
      {transferLot != null && <TransferDialog lotIds={[transferLot]} onClose={() => setTransferLot(null)} />}
      {cardNexusLot != null && <CardNexusListDialog lotIds={[cardNexusLot]} onClose={() => setCardNexusLot(null)} />}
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

/** Inventory ▸ Products: every store product (TCG sealed product and general retail), filtered and with value totals. */
function ProductsSection() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { game: appGame } = useGame();
  const { siteId } = useSite();
  const games = useQuery({ queryKey: ['games'], queryFn: api.games, staleTime: Infinity });
  const gameNames: GameNames = new Map((games.data ?? []).map((g) => [g.id, g.displayName]));
  // The list's own filters (the app's game picker is where it starts).
  const [gameFilter, setGameFilter] = useState<string>(appGame ?? '');
  const [retailCategory, setRetailCategory] = useState('');
  const [lowStock, setLowStock] = useState(false);
  const [search, setSearch] = useState('');
  const q = useDeferredValue(search.trim());
  const filters = { game: gameFilter || undefined, retailCategory: retailCategory || undefined, q: q || undefined, lowStock, siteId };
  const products = useQuery({
    queryKey: ['inventory-products', filters],
    queryFn: () => api.inventoryProducts(filters),
    placeholderData: (previous) => previous,
  });
  const valuation = useQuery({
    queryKey: ['inventory-valuation', siteId ?? null],
    queryFn: () => api.inventoryValuation(siteId),
  });
  const [selected, setSelected] = useState<ProductDto | null>(null);
  const [creating, setCreating] = useState(false);
  const [linking, setLinking] = useState(false);
  const [repricing, setRepricing] = useState(false);
  const isPhone = useIsPhone();
  const { can } = usePermissions();
  const { isPersonal } = useEdition();
  const navigatePage = useNavigate();
  // The drawer follows the list, so a save or link shows at once (a product a filter now hides keeps its last row).
  const shown = selected ? (products.data?.find((p) => p.id === selected.id) ?? selected) : null;
  // A product just saved (or opened as a duplicate) that the filters hide: say so and offer to show it.
  const [hidden, setHidden] = useState<SavedProduct | null>(null);
  const reveal = (p: SavedProduct) => {
    void api.inventoryProducts({ siteId }).then((all) => {
      const product = all.find((x) => x.id === p.id);
      if (product) setSelected(product);
      const visible = products.data?.some((x) => x.id === p.id);
      setHidden(visible ? null : p);
    });
  };
  // `?product=12` (a location's Other items) opens that product, then leaves the address.
  const [searchParams, setSearchParams] = useSearchParams();
  const wanted = Number(searchParams.get('product')) || null;
  const linked = useQuery({
    queryKey: ['inventory-products', { siteId }],
    queryFn: () => api.inventoryProducts({ siteId }),
    enabled: wanted !== null,
  });
  useEffect(() => {
    if (wanted === null || !linked.data || linked.isFetching) return;
    const product = linked.data.find((p) => p.id === wanted);
    if (product) setSelected(product);
    setSearchParams(
      (p) => {
        const next = new URLSearchParams(p);
        next.delete('product');
        return next;
      },
      { replace: true },
    );
  }, [wanted, linked.data, linked.isFetching, setSearchParams]);
  const showAll = () => {
    setGameFilter('');
    setRetailCategory('');
    setLowStock(false);
    setSearch('');
    setHidden(null);
  };
  const gameLabel = (g: string | null) => (g ? (gameNames.get(g) ?? g) : t('inventory.noGameShort'));

  return (
    <Stack spacing={2} sx={{ height: { xs: 'auto', sm: 'calc(100vh - 120px)' } }}>
      <Stack direction="row" alignItems="center" spacing={1} flexWrap="wrap" useFlexGap>
        <Box sx={{ flexGrow: 1 }}>
          <Typography variant="h4" component="h1">{t('inventory.title')}</Typography>
          <Typography variant="body2" color="text.secondary">
            {t('inventory.subtitle')}
          </Typography>
        </Box>
        {can('inventory.create') && (
          <Button variant="outlined" startIcon={<QrCodeScannerIcon />} onClick={() => navigatePage('/inventory/receive')}>
            {t('inventory.receive.button')}
          </Button>
        )}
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
        <Stat label={t('inventory.stats.totalUnits')} value={valuation.data ? fmt.number(valuation.data.totalUnits) : '…'} />
        <Stat label={t('inventory.stats.cost')} value={valuation.data ? fmt.money(valuation.data.totalCost) : '…'} />
        <Stat label={t('inventory.stats.market')} value={valuation.data ? fmt.money(valuation.data.totalMarket) : '…'} />
      </Stack>
      <Stack direction="row" spacing={1} alignItems="center" sx={{ '&:empty': { display: 'none' } }}>
        <InTransitIndicator cards={false} />
        {!!valuation.data?.inTransitUnits && (
          <Typography variant="body2" color="text.secondary">
            {t('inventory.transfers.inTotals', { count: valuation.data.inTransitUnits, countText: fmt.number(valuation.data.inTransitUnits) })}
          </Typography>
        )}
      </Stack>
      <Stack direction={{ xs: 'column', md: 'row' }} spacing={1.5} alignItems={{ md: 'center' }}>
        <TextField
          size="small"
          label={t('inventory.filters.search')}
          placeholder={t('inventory.filters.searchPlaceholder')}
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          sx={{ minWidth: 260, flexGrow: 1 }}
          slotProps={{
            input: {
              startAdornment: (
                <InputAdornment position="start">
                  <SearchIcon fontSize="small" />
                </InputAdornment>
              ),
            },
          }}
        />
        <SelectField
          size="small"
          label={t('inventory.filters.category')}
          value={retailCategory}
          onChange={(e) => setRetailCategory(String(e.target.value ?? ''))}
          sx={{ minWidth: 200 }}
        >
          <MenuItem value="">{t('inventory.filters.allCategories')}</MenuItem>
          {RETAIL_CATEGORIES.map((c) => (
            <MenuItem key={c} value={c}>
              {t(`inventory.retailCategories.${c}`)}
            </MenuItem>
          ))}
        </SelectField>
        <GameSelector
          size="small"
          label={t('common.labels.game')}
          value={gameFilter}
          onChange={setGameFilter}
          options={[
            { value: '', label: t('inventory.filters.allGames'), italic: true },
            { value: NO_GAME, label: t('inventory.filters.noGame'), italic: true },
          ]}
          sx={{ minWidth: 200 }}
        />
        {/* Reorder levels belong to Purchasing, which OmniCard Personal doesn't have. */}
        {!isPersonal && (
          <FormControlLabel
            control={<Switch checked={lowStock} onChange={(e) => setLowStock(e.target.checked)} />}
            label={t('inventory.filters.lowStock')}
          />
        )}
      </Stack>
      {hidden && (
        <Alert
          severity="info"
          onClose={() => setHidden(null)}
          action={
            <Button color="inherit" size="small" onClick={showAll}>
              {t('inventory.hiddenByFilter.show')}
            </Button>
          }
        >
          {t('inventory.hiddenByFilter.message', { name: hidden.name, game: gameLabel(hidden.game) })}
        </Alert>
      )}
      <Box sx={{ flexGrow: 1, minHeight: 0 }}>
        {products.isLoading || !products.data ? (
          <CircularProgress />
        ) : (
          <DataGrid
            rows={products.data}
            columns={buildColumns(t, fmt, gameNames)}
            density="compact"
            // Phone: the page scrolls, so the grid takes its rows' height; the extra columns make room for the name.
            autoHeight={isPhone}
            disableColumnMenu={isPhone}
            initialState={{ columns: { columnVisibilityModel: { sku: false } } }}
            columnVisibilityModel={
              isPhone
                ? { retailCategory: false, game: false, category: false, brand: false, setCode: false, upc: false, sku: false, sellPrice: false }
                : undefined
            }
            disableRowSelectionOnClick
            onRowClick={(p: GridRowParams<ProductDto>) => setSelected(p.row)}
            localeText={{ noRowsLabel: t('inventory.empty') }}
            sx={{ '& .MuiDataGrid-row': { cursor: 'pointer' } }}
          />
        )}
      </Box>

      {shown && <ProductDrawer product={shown} games={gameNames} onClose={() => setSelected(null)} onReveal={reveal} />}
      <LinkToCatalogDialog open={linking} game={gameFilter && gameFilter !== NO_GAME ? gameFilter : undefined} onClose={() => setLinking(false)} />
      <RepriceDialog
        open={repricing}
        onClose={() => setRepricing(false)}
        mode="products"
        game={gameFilter && gameFilter !== NO_GAME ? gameFilter : undefined}
        siteId={siteId}
      />
      <ProductDialog
        open={creating}
        initial={null}
        defaultGame={gameFilter === NO_GAME ? null : gameFilter || appGame || 'Mtg'}
        onClose={() => setCreating(false)}
        onSaved={reveal}
        onOpenExisting={reveal}
      />
    </Stack>
  );
}

/** Inventory ▸ Receive: the reverse-register intake (scan → Add lot, or New product → Add lot). */
function ReceiveSection() {
  const { t } = useTranslation();
  return (
    <Stack spacing={2}>
      <Box>
        <Typography variant="h4" component="h1">{t('inventory.receive.title')}</Typography>
        <Typography variant="body2" color="text.secondary">
          {t('inventory.receive.intro')}
        </Typography>
      </Box>
      <ReceivePanel />
    </Stack>
  );
}

/**
 * The store's inventory (`/inventory/:section?`): Products lists TCG sealed product and general retail products
 * (sleeves, board games, snacks…) with their lots; Receive takes in a delivery by scanning barcodes; Transfers moves stock between sites (Server). Plain
 * `/inventory` (old links) opens Products.
 */
export function InventoryPage() {
  const { section, redirect } = useSectionRoute('/inventory', INVENTORY_SECTIONS);
  if (redirect) return redirect;
  if (!section) return null;
  if (section.key === 'transfers') return <TransfersSection />;
  return section.key === 'receive' ? <ReceiveSection /> : <ProductsSection />;
}
