import { useEffect, useMemo, useState, type MouseEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { Link as RouterLink } from 'react-router-dom';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Chip,
  Dialog,
  FormControlLabel,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,
  InputAdornment,
  Link,
  MenuItem,
  Stack,
  Switch,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import {
  DataGrid,
  GRID_BOOLEAN_COL_DEF,
  type GridColDef,
  type GridColumnVisibilityModel,
  type GridRowSelectionModel,
} from '@mui/x-data-grid';
import CheckIcon from '@mui/icons-material/Check';
import ChecklistIcon from '@mui/icons-material/Checklist';
import ChevronRightIcon from '@mui/icons-material/ChevronRight';
import DownloadIcon from '@mui/icons-material/Download';
import EditIcon from '@mui/icons-material/Edit';
import LockIcon from '@mui/icons-material/Lock';
import PriceChangeIcon from '@mui/icons-material/PriceChange';
import ExpandMoreIcon from '@mui/icons-material/ExpandMore';
import LinkOffIcon from '@mui/icons-material/LinkOff';
import OpenInNewIcon from '@mui/icons-material/OpenInNew';
import SyncIcon from '@mui/icons-material/Sync';
import UnfoldLessIcon from '@mui/icons-material/UnfoldLess';
import UnfoldMoreIcon from '@mui/icons-material/UnfoldMore';
import { api, type ListingFields } from '../../api/client';
import type { CardGroupDto, ListingRowDto } from '../../api/types';
import { useGame } from '../../context/GameContext';
import { useSite } from '../../context/SiteContext';
import { usePermissions } from '../../context/usePermissions';
import { useFormatters } from '../../i18n/format';
import { LanguageChip, languageName } from '../../lib/cardLanguages';
import { orderColumns, PAGE_SIZES } from '../../lib/savedViews';
import { CardHoverPreview, type CardHover } from '../CardHoverPreview';
import { CardContextMenu, useCardMenu } from '../TcgPlayerLink';
import { RepriceDialog } from '../pricing/RepriceDialog';
import { EbayReviseDialog, type EbayReviseTarget } from '../dialogs/EbayReviseDialog';
import { SearchBox } from '../SearchBox';
import { SelectField } from '../SelectField';
import { ColumnLayoutMenu } from '../views/ColumnLayoutMenu';
import { GroupByMenu } from '../views/GroupByMenu';
import { SavedViewPicker } from '../views/SavedViewPicker';
import { useSavedViews } from '../views/useSavedViews';
import { readSearchToken, writeSearchToken } from './listingSearchTokens';
import LocalOfferIcon from '@mui/icons-material/LocalOffer';
import { EbayOfferDialog } from '../ebay/EbayOfferDialog';
import { viewSourceRows } from '../ebay/ebayModel';

const LISTING_CHANNELS = ['Manual', 'TcgPlayer', 'Ebay'];
const LISTING_STATUSES = ['Listed', 'Picked'];

/** Columns the Listings grid can group by, in menu order. Mirrors the server's `ListingGrid.GroupFields`. */
export const LISTING_GROUPABLE_FIELDS = [
  'channel',
  'listingStatus',
  'setCode',
  'rarity',
  'condition',
  'language',
  'isFoil',
  'game',
  'containerName',
  'siteName',
] as const;

/** A grid row: a listing, or (when grouped) a group header dressed as an empty listing with a negative id. */
type Row = ListingRowDto & { group?: CardGroupDto };

const EMPTY_LISTING: ListingRowDto = {
  id: 0, lotId: 0, game: '', gameCardId: '', name: '', setName: '', setCode: '', number: '', rarity: '', category: '', condition: '',
  language: '', isFoil: false, channel: '', status: '', listedPrice: 0, quantity: 0, marketPrice: 0, listedAt: '',
};

/** A sealed-product listing (no condition, language or finish). */
const isSealed = (row: Row) => !!row.category && row.category !== 'Single';

/** Which groups are collapsed: every group follows `byDefault` except those listed in `toggled`. */
interface CollapseState {
  byDefault: boolean;
  toggled: string[];
}
const ALL_EXPANDED: CollapseState = { byDefault: false, toggled: [] };

/** Listed price minus market price per copy; null when the card has no market price. */
const differenceOf = (l: ListingRowDto) => (l.marketPrice > 0 ? l.listedPrice - l.marketPrice : null);

/** Edit an active listing's price, channel, quantity and note. */
function ListingDialog({
  open,
  initial,
  onClose,
}: {
  open: boolean;
  initial: ListingRowDto | null;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const [fields, setFields] = useState<ListingFields>({ listedPrice: 0, channel: 'Manual', quantity: 1, note: '' });
  // The price field keeps its own text so the user can type freely; it reformats to two decimals on blur.
  const [priceText, setPriceText] = useState('0.00');

  // Reset the form whenever the dialog opens for a different listing.
  const key = initial?.id ?? 'none';
  const [formKey, setFormKey] = useState<string | number>(key);
  if (open && formKey !== key) {
    setFormKey(key);
    setFields(
      initial
        ? {
            listedPrice: initial.listedPrice,
            channel: initial.channel,
            quantity: initial.quantity,
            note: initial.note ?? '',
            priceLocked: initial.priceLocked ?? false,
          }
        : { listedPrice: 0, channel: 'Manual', quantity: 1, note: '' },
    );
    setPriceText((initial?.listedPrice ?? 0).toFixed(2));
  }

  const save = useMutation({
    mutationFn: async () => {
      if (initial) await api.listingUpdate(initial.id, fields);
    },
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['listings'] });
      onClose();
    },
  });

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>{initial ? t('sales.listingDialog.titleNamed', { name: initial.name }) : t('sales.listingDialog.title')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <TextField
            label={t('common.labels.price')}
            required
            value={priceText}
            onChange={(e) => {
              const text = e.target.value;
              setPriceText(text);
              const n = Number(text);
              // A price typed in is kept by reprices.
              if (Number.isFinite(n)) setFields((f) => ({ ...f, listedPrice: n, priceLocked: true }));
            }}
            onBlur={() => {
              const n = Number(priceText);
              const price = Number.isFinite(n) && n >= 0 ? n : 0;
              setPriceText(price.toFixed(2));
              setFields((f) => ({ ...f, listedPrice: price }));
            }}
            helperText={
              initial && initial.marketPrice > 0
                ? t('sales.listings.marketHelper', { price: fmt.money(initial.marketPrice) })
                : undefined
            }
            slotProps={{
              input: { startAdornment: <InputAdornment position="start">$</InputAdornment> },
              htmlInput: { inputMode: 'decimal' },
            }}
            autoFocus
          />
          <SelectField
            label={t('common.labels.channel')}
            value={fields.channel}
            onChange={(e) => setFields((f) => ({ ...f, channel: e.target.value }))}
          >
            {LISTING_CHANNELS.map((c) => (
              <MenuItem key={c} value={c}>{t(`common.channels.${c}`)}</MenuItem>
            ))}
          </SelectField>
          <TextField
            label={t('common.labels.quantity')}
            type="number"
            required
            value={fields.quantity}
            onChange={(e) => setFields((f) => ({ ...f, quantity: Number(e.target.value) }))}
            slotProps={{ htmlInput: { min: 1, step: 1 } }}
          />
          <TextField
            label={t('common.labels.note')}
            value={fields.note ?? ''}
            onChange={(e) => setFields((f) => ({ ...f, note: e.target.value }))}
            multiline
            minRows={2}
          />
          <Tooltip describeChild title={t('sales.pricing.lockHint')}>
            <FormControlLabel
              control={
                <Switch
                  checked={!!fields.priceLocked}
                  onChange={(e) => setFields((f) => ({ ...f, priceLocked: e.target.checked }))}
                />
              }
              label={t('sales.pricing.lockPrice')}
            />
          </Tooltip>
          {save.error && <Typography color="error" variant="body2">{(save.error as Error).message}</Typography>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button
          variant="contained"
          disabled={fields.listedPrice < 0 || fields.quantity < 1 || save.isPending}
          onClick={() => save.mutate()}
        >
          {save.isPending ? t('common.states.saving') : t('common.actions.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/**
 * Sales ▸ Listings: every active listing in a grid that works like the Collection grid — the same
 * search syntax (plus `channel:` / `status:`, also set by the two filter boxes), server-side sorting
 * over the whole result (market price and listed-vs-market difference included), paging, column
 * layout, nested row grouping and saved views (page `Listings`). Select mode marks picked or unlists
 * the chosen listings; each row keeps its own pick / edit / eBay / unlist buttons.
 */
export function ListingsTab() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { game } = useGame();
  // Listings follow the top-bar site (a listing is at its copy's site); the Site column and grouping
  // only appear when there are several sites.
  const { siteId, multiSite } = useSite();
  const { can } = usePermissions();
  const [repriceOpen, setRepriceOpen] = useState(false);
  const sv = useSavedViews({ page: 'Listings' });
  const view = sv.state;
  const [search, setSearch] = useState(view.q);
  // Switching views loads its search into the box.
  useEffect(() => setSearch(view.q), [view.q]);

  const { pageSize, sort, dir } = view;
  const [page, setPage] = useState(0);
  const groupFields: string[] = LISTING_GROUPABLE_FIELDS.filter(
    (f) => (f !== 'game' || !game) && (f !== 'siteName' || multiSite),
  );
  const groupColumns = (view.groupColumns ?? []).filter((f) => groupFields.includes(f));
  const grouped = groupColumns.length > 0;
  const groupKey = groupColumns.join(',');
  const [collapse, setCollapse] = useState<CollapseState>(ALL_EXPANDED);
  const [selectMode, setSelectMode] = useState(false);
  const [selected, setSelected] = useState<Map<number, ListingRowDto>>(new Map());
  const [hover, setHover] = useState<CardHover | null>(null);
  const cardMenu = useCardMenu<Row>();
  const [editing, setEditing] = useState<ListingRowDto | null>(null);
  const [editOpen, setEditOpen] = useState(false);
  const openEditor = (l: ListingRowDto) => {
    setEditing(l);
    setEditOpen(true);
  };
  const [reviseTarget, setReviseTarget] = useState<EbayReviseTarget | null>(null);
  const [offerFor, setOfferFor] = useState<ListingRowDto | null>(null);
  // The last bulk/row action's failure; a failed pick usually means no sales location is set.
  const [actionError, setActionError] = useState<{ message: string; pick: boolean } | null>(null);

  // A new scope, sort or page size starts over on page 1 with nothing selected; a new grouping opens
  // every group again.
  useEffect(() => setPage(0), [game, siteId, view.q, sort, dir, pageSize, groupKey]);
  useEffect(() => setSelected(new Map()), [game, siteId, view.q, groupKey]);
  useEffect(() => setCollapse(ALL_EXPANDED), [game, siteId, groupKey]);

  const query = useQuery({
    queryKey: ['listings', 'search', game ?? null, siteId ?? null, view.q, page, pageSize, sort, dir, groupKey, collapse],
    queryFn: () =>
      api.listingSearch({
        game,
        siteId,
        q: view.q,
        skip: page * pageSize,
        take: pageSize,
        sort,
        dir,
        groupBy: groupColumns,
        collapsedByDefault: collapse.byDefault,
        toggled: collapse.toggled,
      }),
    placeholderData: keepPreviousData,
  });
  const data = query.data;
  const total = data?.total ?? 0;

  // Collapsing groups shrinks the list; step back if this page no longer exists.
  useEffect(() => {
    const lastPage = Math.max(0, Math.ceil(total / pageSize) - 1);
    if (data && page > lastPage) setPage(lastPage);
  }, [data, total, page, pageSize]);

  const rows: Row[] = useMemo(
    () =>
      (data?.items ?? []).map((r, i) =>
        r.group ? { ...EMPTY_LISTING, id: -(i + 1), group: r.group } : (r.listing as Row),
      ),
    [data],
  );
  const rowsById = useMemo(() => new Map(rows.filter((r) => !r.group).map((r) => [r.id, r])), [rows]);

  // --- actions -----------------------------------------------------------------------------------
  const invalidate = () => {
    qc.invalidateQueries({ queryKey: ['listings'] });
    qc.invalidateQueries({ queryKey: ['collection'] });
    qc.invalidateQueries({ queryKey: ['location-cards'] });
    qc.invalidateQueries({ queryKey: ['locations'] });
    qc.invalidateQueries({ queryKey: ['dashboard'] });
  };
  const pick = useMutation({
    mutationFn: (lotIds: number[]) => api.listingPick(lotIds),
    onSuccess: () => {
      setActionError(null);
      setSelected(new Map());
      invalidate();
    },
    onError: (e) => setActionError({ message: (e as Error).message, pick: true }),
  });
  const unlist = useMutation({
    // One at a time: each unlist may also shrink or end a shared eBay listing.
    mutationFn: async (lotIds: number[]) => {
      for (const id of lotIds) await api.listingUnlist(id);
    },
    onSuccess: () => {
      setSelected(new Map());
      invalidate();
    },
    onError: (e) => {
      invalidate();
      setActionError({ message: (e as Error).message, pick: false });
    },
  });

  const selectedRows = [...selected.values()];
  const selectedListedLotIds = selectedRows.filter((r) => r.status === 'Listed').map((r) => r.lotId);
  const allListedLotIds = data?.listedLotIds ?? [];

  // --- filters (channel:/status: tokens in the search) -------------------------------------------
  const setToken = (field: 'channel' | 'status', value: string) => {
    const q = writeSearchToken(view.q, field, value || null);
    setSearch(q);
    sv.setState({ q });
  };
  const tokenValue = (field: 'channel' | 'status', options: string[]) => {
    const raw = readSearchToken(view.q, field);
    return options.find((o) => o.toLowerCase() === raw?.toLowerCase()) ?? '';
  };

  // --- grouping ----------------------------------------------------------------------------------
  const toggleGroup = (id: string) =>
    setCollapse((c) => ({
      ...c,
      toggled: c.toggled.includes(id) ? c.toggled.filter((x) => x !== id) : [...c.toggled, id],
    }));
  const setAllCollapsed = (byDefault: boolean) => {
    setCollapse({ byDefault, toggled: [] });
    setPage(0);
  };
  const groupValueLabel = (g: CardGroupDto) => {
    if (g.field === 'isFoil') return g.key === 'true' ? t('common.labels.foil') : t('collection.grouping.nonFoil');
    if (!g.key) {
      if (g.field === 'containerName') return t('collection.grouping.noLocation');
      return t('collection.grouping.none');
    }
    if (g.field === 'channel') return t(`common.channels.${g.key}`, { defaultValue: g.key });
    if (g.field === 'listingStatus') return t(`common.listingStatus.${g.key}`, { defaultValue: g.key });
    if (g.field === 'language') return languageName(t, g.key);
    return g.label || g.key;
  };
  const renderGroupHeader = (g: CardGroupDto) => (
    <Box sx={{ display: 'flex', alignItems: 'center', gap: 0.75, pl: g.level * 3, height: '100%', minWidth: 0 }}>
      {g.collapsed ? <ChevronRightIcon fontSize="small" /> : <ExpandMoreIcon fontSize="small" />}
      <Typography variant="body2" color="text.secondary" noWrap sx={{ flexShrink: 0 }}>
        {t(`collection.grouping.fields.${g.field}`)}:
      </Typography>
      <Typography variant="body2" fontWeight={600} noWrap>
        {groupValueLabel(g)}
      </Typography>
      {g.continued && (
        <Typography variant="caption" color="text.secondary" noWrap sx={{ flexShrink: 0 }}>
          {t('collection.grouping.continued')}
        </Typography>
      )}
      <Typography variant="caption" color="text.secondary" noWrap sx={{ flexShrink: 0, ml: 1 }}>
        {t('sales.listings.groupSummary', { count: g.quantity, value: fmt.money(g.value) })}
      </Typography>
    </Box>
  );

  // --- columns -----------------------------------------------------------------------------------
  const games = useQuery({ queryKey: ['games'], queryFn: api.games, enabled: !game });
  const money = (v: number) => fmt.money(v);
  const hasEngagement = rows.some((r) => !r.group && (r.watchCount != null || r.viewCount != null));
  const allColumns: GridColDef<Row>[] = [
    {
      field: 'name',
      headerName: t('common.labels.name'),
      hideable: false,
      flex: 2,
      minWidth: 160,
      renderCell: (p) => (
        <Box
          component="span"
          onMouseEnter={(e) => p.row.imageUri && setHover({ el: e.currentTarget, url: p.row.imageUri, foil: p.row.isFoil })}
          onMouseLeave={() => setHover(null)}
        >
          {p.row.name}
        </Box>
      ),
    },
    ...(!game
      ? [
          {
            field: 'game',
            headerName: t('collection.grouping.fields.game'),
            width: 100,
            valueFormatter: (v: string) => games.data?.find((g) => g.id === v)?.displayName ?? v,
          } as GridColDef<Row>,
        ]
      : []),
    { field: 'setCode', headerName: t('common.labels.set'), width: 65 },
    { field: 'number', headerName: t('collection.columns.number'), width: 70 },
    {
      field: 'rarity',
      headerName: t('common.labels.rarity'),
      width: 90,
      // Sealed product has no rarity: its category (Box, Pack, …) shows instead.
      valueGetter: (v: string, row: Row) =>
        isSealed(row) ? t(`inventory.categories.${row.category}`, row.category) : v,
    },
    {
      field: 'condition',
      headerName: t('collection.columns.condition'),
      width: 60,
      valueFormatter: (v: string) => (v ? t(`common.conditions.${v}`, v) : ''),
    },
    {
      field: 'language',
      headerName: t('collection.columns.language'),
      width: 70,
      renderCell: (p) => <LanguageChip language={p.row.language} />,
    },
    {
      field: 'isFoil',
      headerName: t('common.labels.foil'),
      width: 50,
      type: 'boolean',
      renderCell: (p) => (isSealed(p.row) ? null : GRID_BOOLEAN_COL_DEF.renderCell?.(p)),
    },
    { field: 'containerName', headerName: t('common.labels.location'), flex: 1, minWidth: 100 },
    ...(multiSite
      ? [{ field: 'siteName', headerName: t('locations.sites.column'), width: 110, sortable: false } satisfies GridColDef<Row>]
      : []),
    {
      field: 'channel',
      headerName: t('common.labels.channel'),
      width: 90,
      valueFormatter: (v: string) => t(`common.channels.${v}`, v),
    },
    {
      field: 'status',
      headerName: t('common.labels.status'),
      width: 80,
      renderCell: (p) => (
        <Chip
          size="small"
          variant={p.row.status === 'Picked' ? 'filled' : 'outlined'}
          label={t(`common.listingStatus.${p.row.status}`, { defaultValue: p.row.status })}
        />
      ),
    },
    {
      field: 'quantity',
      headerName: t('sales.listings.qty'),
      width: 50,
      type: 'number',
      valueFormatter: (v: number) => fmt.number(v),
    },
    {
      field: 'listedPrice',
      headerName: t('common.labels.price'),
      width: 90,
      align: 'right',
      headerAlign: 'right',
      valueFormatter: money,
      // A lock marks a price set by hand, which reprices leave alone.
      renderCell: (p) =>
        p.row.group ? null : (
          <Stack direction="row" spacing={0.5} alignItems="center" justifyContent="flex-end" sx={{ width: '100%' }}>
            {p.row.priceLocked && (
              <Tooltip title={t('sales.pricing.locked')}>
                <LockIcon sx={{ fontSize: 14 }} color="action" />
              </Tooltip>
            )}
            <span>{p.formattedValue}</span>
          </Stack>
        ),
    },
    {
      field: 'marketPrice',
      headerName: t('collection.columns.market'),
      width: 80,
      align: 'right',
      headerAlign: 'right',
      valueFormatter: (v: number) => (v ? fmt.money(v) : ''),
    },
    {
      field: 'difference',
      headerName: t('sales.listings.difference'),
      description: t('sales.listings.differenceTooltip'),
      width: 125,
      align: 'right',
      headerAlign: 'right',
      valueGetter: (_v, row) => (row.group ? null : differenceOf(row)),
      renderCell: (p) => {
        const diff = p.value as number | null;
        if (diff == null) return null;
        const pct = diff / p.row.marketPrice;
        const sign = diff > 0 ? '+' : '';
        return (
          <Box component="span" sx={{ color: diff < 0 ? 'warning.main' : diff > 0 ? 'success.main' : 'text.secondary' }}>
            {sign}
            {fmt.money(diff)} ({sign}
            {fmt.percent(pct, 0)})
          </Box>
        );
      },
    },
    {
      field: 'listedAt',
      headerName: t('sales.listings.listedAt'),
      width: 100,
      valueFormatter: (v: string) => (v ? fmt.date(v) : ''),
    },
    { field: 'note', headerName: t('common.labels.note'), flex: 1, minWidth: 140 },
    // eBay's counts (issue #308): only once a listing on the page has them. eBay never says who watched or viewed.
    ...(hasEngagement
      ? ([
          {
            field: 'watchers',
            headerName: t('sales.listings.watchers'),
            description: t('sales.listings.engagementPrivacy'),
            width: 90,
            align: 'right',
            headerAlign: 'right',
            valueGetter: (_v, row) => (row.group ? null : row.watchCount ?? null),
            valueFormatter: (v: number | null) => (v == null ? '' : fmt.number(v)),
          },
          {
            field: 'views',
            headerName: t('sales.listings.views'),
            description: t('sales.listings.viewsTooltip', { days: 30 }),
            width: 90,
            align: 'right',
            headerAlign: 'right',
            valueGetter: (_v, row) => (row.group ? null : row.viewCount ?? null),
            renderCell: (p) => {
              if (p.value == null) return null;
              const sources = viewSourceRows(p.row.viewSources);
              const text = fmt.number(p.value as number);
              return sources.length === 0 ? (
                text
              ) : (
                <Tooltip
                  title={sources.map((s) => `${t(`sales.listings.viewSources.${s.key}`, s.key)}: ${fmt.number(s.views)}`).join(' · ')}
                >
                  <Box component="span" sx={{ textDecoration: 'underline dotted' }}>
                    {text}
                  </Box>
                </Tooltip>
              );
            },
          },
          {
            field: 'impressions',
            headerName: t('sales.listings.impressions'),
            width: 105,
            align: 'right',
            headerAlign: 'right',
            valueGetter: (_v, row) => (row.group ? null : row.impressionCount ?? null),
            valueFormatter: (v: number | null) => (v == null ? '' : fmt.number(v)),
          },
          {
            field: 'conversion',
            headerName: t('sales.listings.conversion'),
            width: 100,
            align: 'right',
            headerAlign: 'right',
            valueGetter: (_v, row) => (row.group ? null : row.conversionRate ?? null),
            valueFormatter: (v: number | null) => (v == null ? '' : fmt.percent(v, 1)),
          },
        ] satisfies GridColDef<Row>[])
      : []),
  ];

  const actionsColumn: GridColDef<Row> = {
    field: 'actions',
    headerName: '',
    width: 150,
    sortable: false,
    hideable: false,
    disableColumnMenu: true,
    align: 'right',
    renderCell: (p) => {
      const l = p.row;
      if (l.group) return null;
      return (
        <Box onClick={(e) => e.stopPropagation()}>
          {l.status === 'Listed' && (
            <Tooltip title={t('sales.listings.markPicked')}>
              <IconButton size="small" disabled={pick.isPending} onClick={() => pick.mutate([l.lotId])}>
                <CheckIcon fontSize="small" />
              </IconButton>
            </Tooltip>
          )}
          <Tooltip title={t('common.actions.edit')}>
            <IconButton size="small" onClick={() => openEditor(l)}>
              <EditIcon fontSize="small" />
            </IconButton>
          </Tooltip>
          {l.ebayViewUrl && (
            <Tooltip title={t('sales.listings.viewOnEbay')}>
              <IconButton size="small" component="a" href={l.ebayViewUrl} target="_blank" rel="noopener noreferrer">
                <OpenInNewIcon fontSize="small" />
              </IconButton>
            </Tooltip>
          )}
          {l.offerEligible && can('ebay.manage') && (
            <Tooltip title={t('sales.listings.sendOffer')}>
              <IconButton size="small" onClick={() => setOfferFor(l)}>
                <LocalOfferIcon fontSize="small" />
              </IconButton>
            </Tooltip>
          )}
          {l.ebayItemId && (
            <Tooltip title={t('sales.listings.updateOnEbay')}>
              <IconButton
                size="small"
                onClick={() => setReviseTarget({ listingId: l.id, lotId: l.lotId, name: l.name, currentPrice: l.listedPrice })}
              >
                <SyncIcon fontSize="small" />
              </IconButton>
            </Tooltip>
          )}
          <Tooltip title={t('sales.listings.unlist')}>
            <IconButton size="small" disabled={unlist.isPending} onClick={() => unlist.mutate([l.lotId])}>
              <LinkOffIcon fontSize="small" />
            </IconButton>
          </Tooltip>
        </Box>
      );
    },
  };

  // The view's column order and hidden columns; the row buttons always come last.
  const defaultOrder = allColumns.map((c) => c.field);
  const columnsByField = new Map(allColumns.map((c) => [c.field, c]));
  const columns = orderColumns(defaultOrder, view.columnOrder).map((f) => columnsByField.get(f)!);
  const columnVisibility: GridColumnVisibilityModel = Object.fromEntries(
    view.hiddenColumns.filter((f) => f !== 'name').map((f) => [f, false]),
  );
  const visibleColumns = columns.filter((c) => columnVisibility[c.field] !== false);
  // Grouped: a header row spans the whole row from the first visible column, which draws it.
  const gridColumns: GridColDef<Row>[] = [
    ...(grouped
      ? columns.map((c) => {
          if (c.field !== visibleColumns[0]?.field) return c;
          const renderListing = c.renderCell ?? (c.type === 'boolean' ? GRID_BOOLEAN_COL_DEF.renderCell : undefined);
          return {
            ...c,
            colSpan: (_value, row) => (row.group ? visibleColumns.length + 1 : undefined),
            renderCell: (p) =>
              p.row.group ? renderGroupHeader(p.row.group) : renderListing ? renderListing(p) : p.formattedValue ?? p.value,
          } as GridColDef<Row>;
        })
      : columns),
    actionsColumn,
  ];

  const selectionModel: GridRowSelectionModel = useMemo(() => [...selected.keys()], [selected]);
  const onSelectionChange = (model: GridRowSelectionModel) =>
    setSelected((prev) => {
      const next = new Map<number, ListingRowDto>();
      for (const id of model) {
        const row = prev.get(Number(id)) ?? rowsById.get(Number(id));
        if (row) next.set(row.id, row);
      }
      return next;
    });

  const marketGap = data ? data.listedValue - data.marketValue : 0;

  return (
    <Stack spacing={1}>
      <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
        <Button variant="outlined" startIcon={<DownloadIcon />} component="a" href={api.pickListPdfUrl(game, siteId)}>
          {t('sales.listings.pickListPdf')}
        </Button>
        {can('sales.pricing.manage') && (
          <Button variant="outlined" startIcon={<PriceChangeIcon />} onClick={() => setRepriceOpen(true)}>
            {t('sales.pricing.reprice.button')}
          </Button>
        )}
        <Tooltip describeChild title={t('sales.listings.markAllPickedTooltip')}>
          <span>
            <Button
              variant="outlined"
              startIcon={<CheckIcon />}
              disabled={allListedLotIds.length === 0 || pick.isPending}
              onClick={() => pick.mutate(allListedLotIds)}
            >
              {t('sales.listings.markAllPicked', { count: allListedLotIds.length })}
            </Button>
          </span>
        </Tooltip>
      </Stack>
      {actionError && (
        <Alert severity="error" onClose={() => setActionError(null)}>
          {actionError.message}
          {actionError.pick && (
            <>
              {' — '}
              {t('sales.listings.setSalesLocationIn')}{' '}
              <Link component={RouterLink} to="/settings/sales">{t('sales.listings.settings')}</Link>.
            </>
          )}
        </Alert>
      )}

      <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
        <Box sx={{ flexGrow: 1, minWidth: { xs: '100%', sm: 240 } }}>
          <SearchBox value={search} onChange={setSearch} onSubmit={(q) => sv.setState({ q })} context="listings" />
        </Box>
        <SelectField
          label={t('common.labels.channel')}
          size="small"
          value={tokenValue('channel', LISTING_CHANNELS)}
          onChange={(e) => setToken('channel', String(e.target.value))}
          sx={{ minWidth: 140 }}
        >
          <MenuItem value="">{t('sales.listings.allChannels')}</MenuItem>
          {LISTING_CHANNELS.map((c) => (
            <MenuItem key={c} value={c}>{t(`common.channels.${c}`)}</MenuItem>
          ))}
        </SelectField>
        <SelectField
          label={t('common.labels.status')}
          size="small"
          value={tokenValue('status', LISTING_STATUSES)}
          onChange={(e) => setToken('status', String(e.target.value))}
          sx={{ minWidth: 150 }}
        >
          <MenuItem value="">{t('sales.listings.allStatuses')}</MenuItem>
          {LISTING_STATUSES.map((s) => (
            <MenuItem key={s} value={s}>{t(`common.listingStatus.${s}`)}</MenuItem>
          ))}
        </SelectField>
        <SavedViewPicker sv={sv} />
      </Stack>

      <Stack direction="row" spacing={2} alignItems="center" flexWrap="wrap" useFlexGap>
        <ColumnLayoutMenu
          columns={columns.map((c) => ({ field: c.field, label: c.headerName ?? c.field, hideable: c.hideable !== false }))}
          defaultOrder={defaultOrder}
          hidden={view.hiddenColumns}
          onChange={sv.setState}
        />
        <GroupByMenu fields={groupFields} value={groupColumns} onChange={(groupColumns) => sv.setState({ groupColumns })} />
        {grouped && (
          <>
            <Tooltip describeChild title={t('collection.grouping.collapseAllTooltip')}>
              <Button size="small" startIcon={<UnfoldLessIcon />} onClick={() => setAllCollapsed(true)}>
                {t('collection.grouping.collapseAll')}
              </Button>
            </Tooltip>
            <Tooltip describeChild title={t('collection.grouping.expandAllTooltip')}>
              <Button size="small" startIcon={<UnfoldMoreIcon />} onClick={() => setAllCollapsed(false)}>
                {t('collection.grouping.expandAll')}
              </Button>
            </Tooltip>
          </>
        )}
        <Button
          size="small"
          variant={selectMode ? 'contained' : 'outlined'}
          startIcon={<ChecklistIcon />}
          onClick={() => {
            setSelectMode((v) => !v);
            setSelected(new Map());
          }}
        >
          {selectMode ? t('common.actions.done') : t('common.actions.select')}
        </Button>
        {selectMode && selected.size > 0 && (
          <>
            <Typography variant="body2" color="text.secondary">
              {t('sales.listings.selectedCount', { count: selected.size })}
            </Typography>
            <Button
              size="small"
              startIcon={<CheckIcon />}
              disabled={selectedListedLotIds.length === 0 || pick.isPending}
              onClick={() => pick.mutate(selectedListedLotIds)}
            >
              {t('sales.listings.markSelectedPicked', { count: selectedListedLotIds.length })}
            </Button>
            <Button
              size="small"
              color="error"
              startIcon={<LinkOffIcon />}
              disabled={unlist.isPending}
              onClick={() => {
                if (confirm(t('sales.listings.unlistConfirm', { count: selected.size })))
                  unlist.mutate(selectedRows.map((r) => r.lotId));
              }}
            >
              {t('sales.listings.unlist')}
            </Button>
          </>
        )}
        {hasEngagement && (
          <Typography variant="caption" color="text.secondary">
            {t('sales.listings.engagementPrivacy')}
          </Typography>
        )}
        {data && (
          <Typography variant="body2" color="text.secondary" sx={{ ml: { sm: 'auto' } }}>
            {t('sales.listings.summary', {
              count: data.listings,
              copies: fmt.number(data.copies),
              listed: fmt.money(data.listedValue),
              market: fmt.money(data.marketValue),
            })}
            {data.marketValue > 0 && (
              <Box
                component="span"
                sx={{ ml: 0.5, color: marketGap < 0 ? 'warning.main' : marketGap > 0 ? 'success.main' : undefined }}
              >
                ({marketGap > 0 ? '+' : ''}
                {fmt.money(marketGap)})
              </Box>
            )}
          </Typography>
        )}
      </Stack>

      <Box sx={{ height: { xs: '70vh', sm: 'calc(100vh - 340px)' }, minHeight: 360 }}>
        <DataGrid
          rows={rows}
          columns={gridColumns}
          rowCount={total}
          loading={query.isFetching}
          paginationMode="server"
          paginationModel={{ page, pageSize }}
          onPaginationModelChange={(m) => {
            if (m.pageSize !== pageSize) sv.setState({ pageSize: m.pageSize });
            else setPage(m.page);
          }}
          pageSizeOptions={[...PAGE_SIZES]}
          sortingMode="server"
          sortModel={[{ field: sort, sort: dir }]}
          onSortModelChange={(model) =>
            sv.setState(model[0]?.sort ? { sort: model[0].field, dir: model[0].sort } : { sort: 'name', dir: 'asc' })
          }
          columnVisibilityModel={columnVisibility}
          onColumnVisibilityModelChange={(m) => sv.setState({ hiddenColumns: Object.keys(m).filter((f) => m[f] === false) })}
          density="compact"
          checkboxSelection={selectMode}
          isRowSelectable={(p) => !p.row.group}
          disableRowSelectionOnClick
          keepNonExistentRowsSelected
          rowSelectionModel={selectionModel}
          onRowSelectionModelChange={onSelectionChange}
          onRowClick={(p) => {
            const row = p.row as Row;
            if (row.group) toggleGroup(row.group.id);
            else if (!selectMode) openEditor(row);
          }}
          slotProps={{
            row: {
              // Right-click a listing: View on TCGplayer. Group header rows keep the browser's menu.
              onContextMenu: (e: MouseEvent<HTMLElement>) => {
                const id = Number(e.currentTarget.getAttribute('data-id'));
                const row = rows.find((r) => !r.group && r.id === id);
                if (row) cardMenu.open(e, row);
              },
            },
          }}
          getRowClassName={(p) =>
            p.row.group ? 'row-group' : p.indexRelativeToCurrentPage % 2 === 0 ? 'row-even' : 'row-odd'
          }
          localeText={{ noRowsLabel: t('sales.listings.noListings') }}
          sx={{
            '& .row-odd': { bgcolor: 'action.hover' },
            '& .MuiDataGrid-row': { cursor: selectMode ? 'default' : 'pointer' },
            '& .MuiDataGrid-row.row-group': { bgcolor: 'action.selected', cursor: 'pointer' },
          }}
        />
      </Box>

      <CardHoverPreview hover={hover} onClose={() => setHover(null)} />
      <CardContextMenu menu={cardMenu} />
      <ListingDialog open={editOpen} initial={editing} onClose={() => setEditOpen(false)} />
      <RepriceDialog open={repriceOpen} onClose={() => setRepriceOpen(false)} mode="listings" game={game} siteId={siteId} />
      <EbayReviseDialog target={reviseTarget} onClose={() => setReviseTarget(null)} />
      <EbayOfferDialog
        listing={offerFor}
        onClose={() => setOfferFor(null)}
        onSent={() => qc.invalidateQueries({ queryKey: ['listings'] })}
      />
    </Stack>
  );
}
