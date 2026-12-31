import { useEffect, useMemo, useRef, useState, type MouseEvent, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Box,
  Button,
  Checkbox,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  ListItemIcon,
  ListItemText,
  Menu,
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
  GRID_CHECKBOX_SELECTION_COL_DEF,
  type GridColDef,
  type GridColumnVisibilityModel,
  type GridPaginationModel,
  type GridRowSelectionModel,
  type GridSortModel,
} from '@mui/x-data-grid';
import ArrowDownwardIcon from '@mui/icons-material/ArrowDownward';
import ArrowUpwardIcon from '@mui/icons-material/ArrowUpward';
import ChecklistIcon from '@mui/icons-material/Checklist';
import MoreVertIcon from '@mui/icons-material/MoreVert';
import InfoOutlinedIcon from '@mui/icons-material/InfoOutlined';
import SortIcon from '@mui/icons-material/Sort';
import ChevronRightIcon from '@mui/icons-material/ChevronRight';
import ExpandMoreIcon from '@mui/icons-material/ExpandMore';
import UnfoldLessIcon from '@mui/icons-material/UnfoldLess';
import UnfoldMoreIcon from '@mui/icons-material/UnfoldMore';
import DeleteIcon from '@mui/icons-material/Delete';
import DriveFileMoveIcon from '@mui/icons-material/DriveFileMove';
import EditIcon from '@mui/icons-material/Edit';
import FileDownloadIcon from '@mui/icons-material/FileDownload';
import PrintIcon from '@mui/icons-material/Print';
import SyncAltIcon from '@mui/icons-material/SyncAlt';
import ReportProblemOutlinedIcon from '@mui/icons-material/ReportProblemOutlined';
import SellIcon from '@mui/icons-material/Sell';
import ViewWeekIcon from '@mui/icons-material/ViewWeek';
import { api } from '../api/client';
import { EXPORT_FORMATS } from '../lib/exportFormats';
import { BulkChip } from './pricing/BulkChip';
import { HeldChip } from './customerHolds/HeldChip';
import { LanguageChip, languageName } from '../lib/cardLanguages';
import type { CardDto, CardGroupDto, LocationLaneDto } from '../api/types';
import { CardHoverPreview, type CardHover } from './CardHoverPreview';
import { CardRowList } from './CardRowList';
import { CardEditDrawer } from './dialogs/CardEditDrawer';
import { LocationPickerDialog } from './dialogs/LocationPickerDialog';
import { BulkEditCardsDialog } from './dialogs/BulkEditCardsDialog';
import { TransferDialog } from './inventory/transfers/TransferDialog';
import { useCanTransfer } from './inventory/transfers/transferParts';
import { WriteOffDialog } from './inventory/WriteOffDialog';
import { PrintLabelsDialog } from './dialogs/PrintLabelsDialog';
import { usePermissions } from '../context/usePermissions';
import { useFormatters } from '../i18n/format';
import { orderColumns, PAGE_SIZES, type ViewState } from '../lib/savedViews';
import { ColumnLayoutMenu } from './views/ColumnLayoutMenu';
import { GROUPABLE_FIELDS, GroupByMenu } from './views/GroupByMenu';
import { useIsPhone } from '../lib/responsive';
import { CardContextMenu, useCardMenu } from './TcgPlayerLink';
import { combineQueries } from './locationCardFilter';

import { SlabChip } from './slabs/SlabChip';
import HubIcon from '@mui/icons-material/Hub';
import { CardNexusChip } from './cardnexus/CardNexusChip';
import { CardNexusListDialog } from './cardnexus/CardNexusListDialog';
import { useCardNexusConnected } from './cardnexus/useCardNexus';
import { SelectField } from './SelectField';
import { useSite } from '../context/SiteContext';
/** A grid row: a card, or (in grouped mode) a group header dressed as an empty card with a negative id. */
type TableRow = CardDto & { group?: CardGroupDto };

const EMPTY_CARD: CardDto = {
  id: 0, game: '', gameCardId: '', name: '', setName: '', setCode: '', number: '', rarity: '',
  condition: '', language: '', isFoil: false, quantity: 0, stackedIds: [], tags: [], marketPrice: 0,
  isMissing: false, isTraded: false,
};

/** Which groups are collapsed: every group follows `byDefault` except those listed in `toggled`. */
interface CollapseState {
  byDefault: boolean;
  toggled: string[];
}
const ALL_EXPANDED: CollapseState = { byDefault: false, toggled: [] };

// CSV export formats offered for a selection, mirroring the whole-collection export options.
// Labels are resolved from `collection.exportFormats.<value>` at render time.

/**
 * Shared collection card list used by both the Collection page and Location detail. Server-paginated;
 * supports name-stacking, hover artwork preview, a Select mode with bulk move/delete, click-to-open
 * detail drawer, and striped rows. Scope it with `containerId` (location) and/or `game`. The layout —
 * search, sort, page size, stacking, columns and row grouping — is the page's saved-view state
 * (`view`), changed through `onViewChange`.
 *
 * Row grouping (`view.groupColumns`, outermost first) is done by the server over the whole result set
 * and paged as one sequence of group-header + card rows; headers span the row and click to collapse.
 * Which groups are collapsed is per-visit state (groups open expanded), not part of the saved view.
 *
 * In Select mode the selection is kept across pages (it holds each selected row, not just its id), and
 * a group header's checkbox selects every card in that group — on every page and in collapsed
 * subgroups — fetching the group's rows from the server when the page doesn't show them all.
 *
 * On a phone the grid becomes a compact row list (`CardRowList`); a Sort menu stands in for the column
 * headers, the column layout menu is dropped, and the Select-mode actions fold into one menu.
 */
export function CardTable({
  game,
  containerId,
  siteId,
  showLocation = false,
  view,
  onViewChange,
  extraSelectionActions,
  scopeQuery,
  lanes,
}: {
  game?: string;
  containerId?: number;
  /** Narrow to one site (the Collection page passes the top bar's site; a location page doesn't need it). */
  siteId?: number;
  showLocation?: boolean;
  /** A fixed search the page adds to the view's (e.g. the chosen lane: `lane:"2"`). */
  scopeQuery?: string;
  /** The location's lanes when it is split into 2+ (adds the Lane column, lane grouping and Move to lane). */
  lanes?: LocationLaneDto[];
  view: ViewState;
  onViewChange: (patch: Partial<ViewState>) => void;
  /** More Select-mode actions (e.g. a deck box's "Return to where it came from"), placed before Delete;
   * each gets the selected lot ids. */
  extraSelectionActions?: { key: string; icon: ReactNode; label: string; onClick: (lotIds: number[]) => void }[];
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { stacked, pageSize, sort: sortField, dir: sortDir } = view;
  // The search sent to the server: the page's fixed scope plus the view's own search.
  const q = combineQueries(scopeQuery, view.q);
  const hasLanes = (lanes?.length ?? 0) >= 2;
  // The Site column / grouping: beside the Location column, once there's more than one site.
  const { multiSite } = useSite();
  const showSite = showLocation && multiSite;
  const [page, setPage] = useState(0);
  const pagination: GridPaginationModel = { page, pageSize };
  const sortModel: GridSortModel = [{ field: sortField, sort: sortDir }];
  const canTransfer = useCanTransfer();
  const [transferOpen, setTransferOpen] = useState(false);
  const [selectMode, setSelectMode] = useState(false);
  // Selected rows by id, kept across pages so a selection can span them (and whole groups).
  const [selected, setSelected] = useState<Map<number, CardDto>>(new Map());
  // Each group's row ids, once fetched for its checkbox; dropped whenever the data may have changed.
  const [groupMembers, setGroupMembers] = useState<Map<string, number[]>>(new Map());
  // Bumped when the scope changes, so a group fetch that started before it is ignored.
  const scopeVersion = useRef(0);
  const [detailCardId, setDetailCardId] = useState<number | null>(null);
  const cardMenu = useCardMenu<CardDto>();
  const [moveOpen, setMoveOpen] = useState(false);
  const [hover, setHover] = useState<CardHover | null>(null);
  const isPhone = useIsPhone();
  const [sortAnchor, setSortAnchor] = useState<HTMLElement | null>(null);
  const [actionsAnchor, setActionsAnchor] = useState<HTMLElement | null>(null);

  // Row grouping. Game grouping only means something across games; location only where it's shown.
  const groupFields: string[] = GROUPABLE_FIELDS.filter(
    (f) => (f !== 'game' || !game) && (f !== 'containerName' || showLocation) && (f !== 'siteName' || showSite) && (f !== 'section' || hasLanes),
  );
  const groupColumns = (view.groupColumns ?? []).filter((f) => groupFields.includes(f));
  const grouped = groupColumns.length > 0;
  const groupKey = groupColumns.join(',');
  const [collapse, setCollapse] = useState<CollapseState>(ALL_EXPANDED);

  // Reset to the first page whenever the scope/mode changes so we never sit on an out-of-range page.
  // A new sort or page size also starts over: the server sorts the whole result set.
  useEffect(() => setPage(0), [game, q, containerId, siteId, stacked, sortField, sortDir, pageSize, groupKey]);

  // A different scope (or stacking / grouping, which changes the row ids) starts a fresh selection.
  useEffect(() => {
    scopeVersion.current++;
    setSelected(new Map());
    setGroupMembers(new Map());
  }, [game, q, containerId, siteId, stacked, groupKey]);

  // A different grouping (or scope) starts with every group open again.
  useEffect(() => setCollapse(ALL_EXPANDED), [game, containerId, siteId, groupKey]);

  const query = useQuery({
    queryKey: [
      'collection', containerId ?? null, game ?? null, q ?? '', stacked,
      pagination.page, pagination.pageSize, sortField, sortDir, siteId ?? null,
    ],
    queryFn: () =>
      api.collection({
        game,
        q,
        containerId,
        siteId,
        stacked,
        skip: pagination.page * pagination.pageSize,
        take: pagination.pageSize,
        sort: sortField,
        dir: sortDir,
      }),
    placeholderData: keepPreviousData,
    enabled: !grouped,
  });

  const groupedQuery = useQuery({
    queryKey: [
      'collection', 'grouped', containerId ?? null, game ?? null, q ?? '', stacked,
      pagination.page, pagination.pageSize, sortField, sortDir, groupKey, collapse, siteId ?? null,
    ],
    queryFn: () =>
      api.collectionGrouped({
        game,
        q,
        containerId,
        siteId,
        stacked,
        skip: pagination.page * pagination.pageSize,
        take: pagination.pageSize,
        sort: sortField,
        dir: sortDir,
        groupBy: groupColumns,
        collapsedByDefault: collapse.byDefault,
        toggled: collapse.toggled,
      }),
    placeholderData: keepPreviousData,
    enabled: grouped,
  });
  const total = (grouped ? groupedQuery.data?.total : query.data?.total) ?? 0;

  // Collapsing groups shrinks the list; step back if this page no longer exists.
  useEffect(() => {
    const lastPage = Math.max(0, Math.ceil(total / pageSize) - 1);
    if (grouped && groupedQuery.data && page > lastPage) setPage(lastPage);
  }, [grouped, groupedQuery.data, total, page, pageSize]);

  const tableRows: TableRow[] = useMemo(
    () =>
      grouped
        ? (groupedQuery.data?.items ?? []).map((r, i) =>
            r.group ? { ...EMPTY_CARD, id: -(i + 1), group: r.group } : r.card!,
          )
        : query.data?.items ?? [],
    [grouped, groupedQuery.data, query.data],
  );
  const rows: CardDto[] = useMemo(() => tableRows.filter((r) => !r.group), [tableRows]);

  const toggleGroup = (id: string) =>
    setCollapse((c) => ({
      ...c,
      toggled: c.toggled.includes(id) ? c.toggled.filter((x) => x !== id) : [...c.toggled, id],
    }));
  const setAllCollapsed = (byDefault: boolean) => {
    setCollapse({ byDefault, toggled: [] });
    setPage(0);
  };

  /** A group's value as shown in its header; server data (set / location / game names) is shown as is. */
  const groupValueLabel = (g: CardGroupDto) => {
    if (g.field === 'isFoil') return g.key === 'true' ? t('common.labels.foil') : t('collection.grouping.nonFoil');
    if (!g.key) {
      if (g.field === 'listingStatus') return t('collection.grouping.notListed');
      if (g.field === 'containerName') return t('collection.grouping.noLocation');
      if (g.field === 'section') return t('collection.grouping.noLane');
      return t('collection.grouping.none');
    }
    if (g.field === 'language') return languageName(t, g.key);
    if (g.field === 'listingStatus') return t(`common.listingStatus.${g.key}`, { defaultValue: g.key });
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
        {t('collection.grouping.summary', { count: g.quantity, value: fmt.money(g.value) })}
      </Typography>
    </Box>
  );
  const lotIdsOf = (c: CardDto) => (c.stackedIds.length ? c.stackedIds : [c.id]);
  const rowsById = useMemo(() => new Map(rows.map((c) => [c.id, c])), [rows]);
  const selectedRows = useMemo(() => [...selected.values()], [selected]);
  const selectedLotIds = useMemo(() => selectedRows.flatMap(lotIdsOf), [selectedRows]);
  const selectionModel: GridRowSelectionModel = useMemo(() => [...selected.keys()], [selected]);
  const onSelectionChange = (model: GridRowSelectionModel) =>
    setSelected((prev) => {
      const next = new Map<number, CardDto>();
      for (const id of model) {
        const row = prev.get(Number(id)) ?? rowsById.get(Number(id));
        if (row) next.set(row.id, row);
      }
      return next;
    });

  // The card rows under each group header on this page: a header owns the rows until the next header
  // at its own level or above. That's the whole group only when the page holds all of its rows.
  const pageMembers = useMemo(() => {
    const members = new Map<string, number[]>();
    const open: CardGroupDto[] = [];
    for (const r of tableRows) {
      if (r.group) {
        while (open.length && open[open.length - 1].level >= r.group.level) open.pop();
        open.push(r.group);
        if (!members.has(r.group.id)) members.set(r.group.id, []);
      } else for (const g of open) members.get(g.id)!.push(r.id);
    }
    return members;
  }, [tableRows]);

  /** Whether all, some or none of a group's cards are selected (a partly known group is never "all"). */
  const groupSelection = (g: CardGroupDto): 'all' | 'some' | 'none' => {
    const ids = groupMembers.get(g.id) ?? pageMembers.get(g.id) ?? [];
    const count = ids.filter((id) => selected.has(id)).length;
    const complete = groupMembers.has(g.id) || ids.length === g.rows;
    if (complete && count > 0 && count === ids.length) return 'all';
    return count > 0 ? 'some' : 'none';
  };

  const selectGroup = useMutation({
    mutationFn: async (g: CardGroupDto) => {
      const version = scopeVersion.current;
      const onPage = pageMembers.get(g.id) ?? [];
      const cards =
        onPage.length === g.rows
          ? onPage.map((id) => rowsById.get(id)!)
          : await api.collectionGroupCards({ game, q, containerId, siteId, stacked, groupBy: groupColumns, groupId: g.id });
      return { g, cards, version };
    },
    onSuccess: ({ g, cards, version }) => {
      if (version !== scopeVersion.current) return;
      setGroupMembers((m) => new Map(m).set(g.id, cards.map((c) => c.id)));
      setSelected((prev) => {
        const next = new Map(prev);
        // Prefer the page's copy of a row: it carries the art and tags the group fetch leaves out.
        for (const c of cards) next.set(c.id, rowsById.get(c.id) ?? c);
        return next;
      });
    },
  });
  const toggleGroupSelection = (g: CardGroupDto) => {
    if (groupSelection(g) !== 'all') {
      selectGroup.mutate(g);
      return;
    }
    const ids = groupMembers.get(g.id) ?? pageMembers.get(g.id) ?? [];
    setSelected((prev) => {
      const next = new Map(prev);
      for (const id of ids) next.delete(id);
      return next;
    });
  };

  const renderGroupCheckbox = (g: CardGroupDto) => {
    if (selectGroup.isPending && selectGroup.variables?.id === g.id) return <CircularProgress size={18} />;
    const state = groupSelection(g);
    const label = state === 'all' ? t('collection.grouping.deselectGroup') : t('collection.grouping.selectGroup');
    return (
      // Beside the box, not below it, and never hoverable: it would sit over the next row's checkbox.
      <Tooltip title={label} placement="right" disableInteractive>
        <Checkbox
          size="small"
          checked={state === 'all'}
          indeterminate={state === 'some'}
          disabled={selectGroup.isPending}
          inputProps={{ 'aria-label': label }}
          // A click on the header row collapses the group; the checkbox only selects.
          onClick={(e) => e.stopPropagation()}
          onChange={() => toggleGroupSelection(g)}
        />
      </Tooltip>
    );
  };
  // Bulk listing lists each selected lot as a whole at its row's market price. Rows already on the
  // market (listingStatus set) are excluded here so we never attempt to re-list them, and so are slabs:
  // the market price is the raw card's.
  const selectedListItems = useMemo(
    () =>
      selectedRows
        .filter((row) => !row.listingStatus && !row.slab)
        .flatMap((row) => lotIdsOf(row).map((lotId) => ({ lotId, price: row.marketPrice }))),
    [selectedRows],
  );
  const alreadyListedCount = useMemo(
    () => selectedRows.filter((r) => r.listingStatus).length,
    [selectedRows],
  );
  const slabsLeftOut = useMemo(() => selectedRows.filter((r) => r.slab && !r.listingStatus).length, [selectedRows]);
  const [bulkListOpen, setBulkListOpen] = useState(false);
  const [cardNexusLots, setCardNexusLots] = useState<number[] | null>(null);
  const cardNexus = useCardNexusConnected();
  const [bulkEditOpen, setBulkEditOpen] = useState(false);
  const [labelsOpen, setLabelsOpen] = useState(false);
  const [shrinkageOpen, setShrinkageOpen] = useState(false);
  const { can } = usePermissions();
  const [bulkChannel, setBulkChannel] = useState('Manual');
  const [bulkNote, setBulkNote] = useState('');
  const [exportAnchor, setExportAnchor] = useState<HTMLElement | null>(null);
  const exportCsv = useMutation({
    mutationFn: (format: string) => api.exportSelection(selectedLotIds, format),
    onSettled: () => setExportAnchor(null),
  });

  const refresh = () => {
    qc.invalidateQueries({ queryKey: ['collection'] });
    qc.invalidateQueries({ queryKey: ['location'] });
    qc.invalidateQueries({ queryKey: ['locations'] });
    qc.invalidateQueries({ queryKey: ['dashboard'] });
    setSelected(new Map());
    setGroupMembers(new Map());
  };
  const move = useMutation({
    mutationFn: ({ target, lane }: { target: number; lane?: string | null }) =>
      api.cardMove(selectedLotIds, target, lane ?? undefined),
    onSuccess: refresh,
  });
  // Move to lane: within this location, to the lane picked from the menu.
  const [laneAnchor, setLaneAnchor] = useState<HTMLElement | null>(null);
  const moveToLane = useMutation({
    mutationFn: (lane: string) => api.cardMove(selectedLotIds, containerId!, lane),
    onSuccess: refresh,
    onSettled: () => setLaneAnchor(null),
  });
  const del = useMutation({
    mutationFn: () => Promise.all(selectedLotIds.map((id) => api.cardDelete(id))).then(() => undefined),
    onSuccess: refresh,
  });
  const bulkList = useMutation({
    mutationFn: () =>
      api.listingBulkCreate({ items: selectedListItems, channel: bulkChannel, note: bulkNote || null }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['listings'] });
      refresh();
      setBulkListOpen(false);
      setBulkNote('');
    },
  });

  const allColumns: GridColDef<TableRow>[] = [
    {
      field: 'name',
      headerName: t('common.labels.name'),
      hideable: false,
      flex: 2,
      minWidth: 200,
      renderCell: (p) => {
        const count = p.row.stackedIds.length;
        return (
          <Box
            component="span"
            onMouseEnter={(e) => p.row.imageUri && setHover({ el: e.currentTarget, url: p.row.imageUri, foil: p.row.isFoil })}
            onMouseLeave={() => setHover(null)}
          >
            {p.row.name}
            {count > 1 && (
              <Typography component="span" variant="caption" color="text.secondary">
                {' · '}
                {t('collection.printings', { count })}
              </Typography>
            )}
          </Box>
        );
      },
    },
    { field: 'setCode', headerName: t('common.labels.set'), width: 90 },
    { field: 'number', headerName: t('collection.columns.number'), width: 80 },
    { field: 'rarity', headerName: t('common.labels.rarity'), width: 90 },
    { field: 'condition', headerName: t('collection.columns.condition'), width: 80 },
    {
      field: 'grade',
      headerName: t('slabs.fields.grade'),
      width: 100,
      valueGetter: (_v, row) => row.slab?.grade ?? '',
      renderCell: (p) => <SlabChip slab={p.row.slab} small />,
    },
    {
      field: 'language',
      headerName: t('collection.columns.language'),
      width: 70,
      // English is the default — only call out foreign copies.
      renderCell: (p) => <LanguageChip language={p.row.language} />,
    },
    { field: 'isFoil', headerName: t('common.labels.foil'), width: 70, type: 'boolean' },
    { field: 'quantity', headerName: t('collection.columns.quantity'), width: 70, type: 'number', align: 'right', headerAlign: 'right' },
    {
      field: 'marketPrice',
      headerName: t('collection.columns.market'),
      width: 130,
      align: 'right',
      headerAlign: 'right',
      valueFormatter: (v: number) => (v ? fmt.money(v) : ''),
      // A bulk card keeps its own price here; the chip says totals count it at the bulk rate.
      renderCell: (p) =>
        p.row.isBulk ? (
          <Stack direction="row" spacing={0.5} alignItems="center" justifyContent="flex-end" sx={{ height: '100%' }}>
            <BulkChip unitValue={p.row.bulkUnitValue} />
            <span>{p.formattedValue}</span>
          </Stack>
        ) : (
          p.formattedValue
        ),
    },
    {
      field: 'listingStatus',
      headerName: t('common.labels.status'),
      width: 100,
      sortable: false,
      renderCell: (p) => (
        <>
          {p.row.listingStatus && (
            <Tooltip
              title={
                p.row.listingStatus === 'Picked'
                  ? t('collection.status.pickedTooltip')
                  : t('collection.status.listedTooltip')
              }
            >
              <Chip
                size="small"
                color="warning"
                variant="outlined"
                label={t(`common.listingStatus.${p.row.listingStatus}`, { defaultValue: p.row.listingStatus })}
              />
            </Tooltip>
          )}
          <CardNexusChip status={p.row.cardNexusStatus} />
          {!!p.row.heldCopies && <HeldChip copies={p.row.heldCopies} heldFor={p.row.heldFor} />}
        </>
      ),
    },
    ...(showSite
      ? [{ field: 'siteName', headerName: t('locations.sites.column'), width: 130, sortable: false } as GridColDef<TableRow>]
      : []),
    ...(showLocation
      ? [{ field: 'containerName', headerName: t('common.labels.location'), flex: 1, minWidth: 120 } as GridColDef<TableRow>]
      : []),
    ...(hasLanes
      ? [{ field: 'section', headerName: t('collection.columns.lane'), width: 100 } as GridColDef<TableRow>]
      : []),
  ];

  // The view's column order and hidden columns. Hidden columns stay in the grid (switched off through
  // its visibility model) so the grid's own column menu can show them again.
  const defaultOrder = allColumns.map((c) => c.field);
  const columnsByField = new Map(allColumns.map((c) => [c.field, c]));
  const columns = orderColumns(defaultOrder, view.columnOrder).map((f) => columnsByField.get(f)!);
  const columnVisibility: GridColumnVisibilityModel = Object.fromEntries(
    view.hiddenColumns.filter((f) => f !== 'name').map((f) => [f, false]),
  );

  // Grouped: a header row spans the whole row from the first visible column, which draws it. In Select
  // mode the checkbox column (placed explicitly) gives each header its group checkbox.
  const visibleColumns = columns.filter((c) => columnVisibility[c.field] !== false);
  const checkboxColumn: GridColDef<TableRow> = {
    ...GRID_CHECKBOX_SELECTION_COL_DEF,
    renderCell: (p) => (p.row.group ? renderGroupCheckbox(p.row.group) : GRID_CHECKBOX_SELECTION_COL_DEF.renderCell!(p)),
  };
  const gridColumns: GridColDef<TableRow>[] = grouped
    ? [...(selectMode ? [checkboxColumn] : []), ...columns.map((c) => {
        if (c.field !== visibleColumns[0]?.field) return c;
        const renderCard = c.renderCell ?? (c.type === 'boolean' ? GRID_BOOLEAN_COL_DEF.renderCell : undefined);
        return {
          ...c,
          colSpan: (_value, row) => (row.group ? visibleColumns.length : undefined),
          renderCell: (p) =>
            p.row.group ? renderGroupHeader(p.row.group) : renderCard ? renderCard(p) : p.formattedValue ?? p.value,
        } as GridColDef<TableRow>;
      })]
    : columns;

  const toggleSelected = (row: CardDto) =>
    setSelected((prev) => {
      const next = new Map(prev);
      if (next.has(row.id)) next.delete(row.id);
      else next.set(row.id, row);
      return next;
    });
  const confirmDelete = () => {
    if (confirm(t('collection.confirmDelete', { count: selectedLotIds.length }))) del.mutate();
  };

  // Select-mode actions on the selection: a row of buttons, or one menu on a phone. `onClick` gets the
  // element to anchor a follow-up menu (the export formats) to.
  const selectionActions: {
    key: string;
    icon: ReactNode;
    label: string;
    onClick: (el: HTMLElement) => void;
    disabled?: boolean;
    color?: 'error';
  }[] = [
    { key: 'move', icon: <DriveFileMoveIcon />, label: t('collection.moveTo'), onClick: () => setMoveOpen(true) },
    ...(hasLanes && containerId != null
      ? [
          {
            key: 'lane',
            icon: <ViewWeekIcon />,
            label: t('collection.moveToLane'),
            onClick: (el: HTMLElement) => setLaneAnchor(el),
            disabled: moveToLane.isPending,
          },
        ]
      : []),
    { key: 'edit', icon: <EditIcon />, label: t('collection.bulkEdit'), onClick: () => setBulkEditOpen(true) },
    { key: 'list', icon: <SellIcon />, label: t('collection.listForSale'), onClick: () => setBulkListOpen(true) },
    ...(cardNexus && can('sales.listings.create')
      ? [{ key: 'cardnexus', icon: <HubIcon />, label: t('sales.cardNexus.list'), onClick: () => setCardNexusLots(selectedRows.flatMap(lotIdsOf)) }]
      : []),
    {
      key: 'export',
      icon: <FileDownloadIcon />,
      label: t('collection.exportCsv'),
      onClick: (el) => setExportAnchor(el),
      disabled: exportCsv.isPending,
    },
    ...(can('labels.print')
      ? [{ key: 'labels', icon: <PrintIcon />, label: t('labels.print'), onClick: () => setLabelsOpen(true) }]
      : []),
    ...(canTransfer
      ? [{ key: 'transfer', icon: <SyncAltIcon />, label: t('collection.transferToSite'), onClick: () => setTransferOpen(true) }]
      : []),
    ...(can('inventory.writeoff')
      ? [
          {
            key: 'shrinkage',
            icon: <ReportProblemOutlinedIcon />,
            label: t('collection.recordShrinkage'),
            onClick: () => setShrinkageOpen(true),
          },
        ]
      : []),
    ...(extraSelectionActions ?? []).map((a) => ({ ...a, onClick: () => a.onClick(selectedLotIds) })),
    {
      key: 'delete',
      icon: <DeleteIcon />,
      label: t('common.actions.delete'),
      onClick: confirmDelete,
      disabled: del.isPending,
      color: 'error',
    },
  ];

  // Phone: a Sort menu stands in for the grid's clickable column headers. Picking the current field
  // again flips its direction.
  const sortableColumns = columns.filter((c) => c.sortable !== false);
  const sortMenu = (
    <>
      <Button size="small" startIcon={<SortIcon />} onClick={(e) => setSortAnchor(e.currentTarget)}>
        {t('collection.mobile.sort')}
      </Button>
      <Menu anchorEl={sortAnchor} open={!!sortAnchor} onClose={() => setSortAnchor(null)}>
        {sortableColumns.map((c) => {
          const active = sortField === c.field;
          return (
            <MenuItem
              key={c.field}
              selected={active}
              onClick={() => {
                onViewChange({ sort: c.field, dir: active ? (sortDir === 'asc' ? 'desc' : 'asc') : sortDir });
                setSortAnchor(null);
              }}
            >
              <ListItemIcon>
                {active &&
                  (sortDir === 'asc' ? <ArrowUpwardIcon fontSize="small" /> : <ArrowDownwardIcon fontSize="small" />)}
              </ListItemIcon>
              <ListItemText>{c.headerName ?? c.field}</ListItemText>
            </MenuItem>
          );
        })}
      </Menu>
    </>
  );

  return (
    <>
      <Stack direction="row" spacing={isPhone ? 1 : 2} alignItems="center" flexWrap="wrap" useFlexGap sx={{ mb: 1 }}>
        <FormControlLabel
          control={<Switch checked={stacked} onChange={(e) => onViewChange({ stacked: e.target.checked })} />}
          label={isPhone ? t('collection.mobile.stack') : t('collection.stackDuplicates')}
        />
        {isPhone ? (
          sortMenu
        ) : (
          <ColumnLayoutMenu
            columns={columns.map((c) => ({ field: c.field, label: c.headerName ?? c.field, hideable: c.hideable !== false }))}
            defaultOrder={defaultOrder}
            hidden={view.hiddenColumns}
            onChange={onViewChange}
          />
        )}
        <GroupByMenu fields={groupFields} value={groupColumns} onChange={(groupColumns) => onViewChange({ groupColumns })} />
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
        {selectMode && selectGroup.isError && (
          <Typography variant="body2" color="error">
            {t('collection.grouping.selectGroupFailed')}
          </Typography>
        )}
        {selectMode && selectedLotIds.length > 0 && (
          <>
            <Typography variant="body2" color="text.secondary">
              {t('collection.selectedCount', { count: selectedLotIds.length })}
            </Typography>
            {isPhone ? (
              <>
                <Button
                  size="small"
                  variant="outlined"
                  startIcon={<MoreVertIcon />}
                  onClick={(e) => setActionsAnchor(e.currentTarget)}
                >
                  {t('collection.mobile.actions')}
                </Button>
                <Menu anchorEl={actionsAnchor} open={!!actionsAnchor} onClose={() => setActionsAnchor(null)}>
                  {selectionActions.map((a) => (
                    <MenuItem
                      key={a.key}
                      disabled={a.disabled}
                      sx={a.color ? { color: `${a.color}.main` } : undefined}
                      onClick={() => {
                        const el = actionsAnchor!;
                        setActionsAnchor(null);
                        a.onClick(el);
                      }}
                    >
                      <ListItemIcon sx={a.color ? { color: `${a.color}.main` } : undefined}>{a.icon}</ListItemIcon>
                      <ListItemText>{a.label}</ListItemText>
                    </MenuItem>
                  ))}
                </Menu>
              </>
            ) : (
              selectionActions.map((a) => (
                <Button
                  key={a.key}
                  size="small"
                  color={a.color}
                  startIcon={a.icon}
                  disabled={a.disabled}
                  onClick={(e) => a.onClick(e.currentTarget)}
                >
                  {a.label}
                </Button>
              ))
            )}
            <Menu anchorEl={laneAnchor} open={!!laneAnchor} onClose={() => setLaneAnchor(null)}>
              {(lanes ?? []).map((l) => (
                <MenuItem key={l.id} onClick={() => moveToLane.mutate(l.name)}>
                  {l.name}
                </MenuItem>
              ))}
            </Menu>
            {(moveToLane.isError || move.isError) && (
              <Typography variant="body2" color="error">
                {((moveToLane.error ?? move.error) as Error).message}
              </Typography>
            )}
            <Menu anchorEl={exportAnchor} open={!!exportAnchor} onClose={() => setExportAnchor(null)}>
              {EXPORT_FORMATS.map((f) => (
                <MenuItem key={f} onClick={() => exportCsv.mutate(f)}>
                  {t(`collection.exportFormats.${f}`)}
                </MenuItem>
              ))}
            </Menu>
          </>
        )}
      </Stack>

      {isPhone ? (
        <CardRowList
          rows={tableRows}
          loading={grouped ? groupedQuery.isFetching : query.isFetching}
          showLocation={showLocation}
          selectMode={selectMode}
          isSelected={(id) => selected.has(id)}
          onToggleSelect={toggleSelected}
          onOpen={(row) => setDetailCardId(row.id)}
          onToggleGroup={toggleGroup}
          renderGroupHeader={renderGroupHeader}
          renderGroupCheckbox={renderGroupCheckbox}
          onPreview={setHover}
          page={page}
          pageSize={pageSize}
          total={total}
          onPageChange={setPage}
        />
      ) : (
        <Box sx={{ flexGrow: 1, minHeight: 0 }}>
          <DataGrid
            rows={tableRows}
            columns={gridColumns}
            rowCount={total}
            loading={grouped ? groupedQuery.isFetching : query.isFetching}
            paginationMode="server"
            paginationModel={pagination}
            onPaginationModelChange={(m) => {
              if (m.pageSize !== pageSize) onViewChange({ pageSize: m.pageSize });
              else setPage(m.page);
            }}
            pageSizeOptions={[...PAGE_SIZES]}
            sortingMode="server"
            sortModel={sortModel}
            onSortModelChange={(model) =>
              onViewChange(
                model[0]?.sort
                  ? { sort: model[0].field, dir: model[0].sort }
                  : { sort: 'name', dir: 'asc' },
              )
            }
            columnVisibilityModel={columnVisibility}
            onColumnVisibilityModelChange={(m) =>
              onViewChange({ hiddenColumns: Object.keys(m).filter((f) => m[f] === false) })
            }
            density="compact"
            checkboxSelection={selectMode}
            isRowSelectable={(p) => !p.row.group}
            disableRowSelectionOnClick
            keepNonExistentRowsSelected
            rowSelectionModel={selectionModel}
            onRowSelectionModelChange={onSelectionChange}
            onRowClick={(p) => {
              const row = p.row as TableRow;
              if (row.group) toggleGroup(row.group.id);
              else if (!selectMode) setDetailCardId(row.id);
            }}
            slotProps={{
              row: {
                // Right-click a card: details / View on TCGplayer. Group header rows keep the browser's menu.
                onContextMenu: (e: MouseEvent<HTMLElement>) => {
                  const id = Number(e.currentTarget.getAttribute('data-id'));
                  const row = rows.find((r) => r.id === id);
                  if (row) cardMenu.open(e, row);
                },
              },
            }}
            getRowClassName={(p) =>
              p.row.group ? 'row-group' : p.indexRelativeToCurrentPage % 2 === 0 ? 'row-even' : 'row-odd'
            }
            sx={{
              height: '100%',
              '& .row-odd': { bgcolor: 'action.hover' },
              '& .MuiDataGrid-row': { cursor: selectMode ? 'default' : 'pointer' },
              '& .MuiDataGrid-row.row-group': { bgcolor: 'action.selected', cursor: 'pointer' },
            }}
          />
        </Box>
      )}

      {/* Hover artwork preview */}
      <CardHoverPreview hover={hover} onClose={() => setHover(null)} />

      <CardEditDrawer cardId={detailCardId} onClose={() => setDetailCardId(null)} />
      <CardContextMenu menu={cardMenu}>
        {(card, close) => [
          <MenuItem
            key="details"
            onClick={() => {
              setDetailCardId(card.id);
              close();
            }}
          >
            <InfoOutlinedIcon fontSize="small" sx={{ mr: 1 }} />
            {t('common.actions.cardDetails')}
          </MenuItem>,
        ]}
      </CardContextMenu>

      <PrintLabelsDialog
        open={labelsOpen}
        request={{ lotIds: selectedLotIds }}
        title={t('labels.printDialog.titleCount', { count: selectedLotIds.length, countText: fmt.number(selectedLotIds.length) })}
        onClose={() => setLabelsOpen(false)}
      />
      {transferOpen && <TransferDialog lotIds={selectedLotIds} onClose={() => setTransferOpen(false)} />}
      <WriteOffDialog
        lotIds={shrinkageOpen ? selectedLotIds : null}
        mode="shrinkage"
        onClose={() => setShrinkageOpen(false)}
        onDone={refresh}
      />
      <BulkEditCardsDialog
        open={bulkEditOpen}
        lotIds={selectedLotIds}
        onClose={() => setBulkEditOpen(false)}
        onApplied={refresh}
      />

      <LocationPickerDialog
        open={moveOpen}
        title={t('collection.moveDialogTitle', { count: selectedLotIds.length })}
        excludeId={containerId}
        cardGames={[...new Set(selectedRows.map((r) => r.game))]}
        withLane
        onPick={(id, lane) => {
          setMoveOpen(false);
          move.mutate({ target: id, lane });
        }}
        onClose={() => setMoveOpen(false)}
      />

      {cardNexusLots && <CardNexusListDialog lotIds={cardNexusLots} onClose={() => setCardNexusLots(null)} />}

      <Dialog open={bulkListOpen} onClose={() => setBulkListOpen(false)} fullWidth maxWidth="xs">
        <DialogTitle>{t('collection.bulkList.title', { count: selectedListItems.length })}</DialogTitle>
        <DialogContent>
          <Stack spacing={2} sx={{ mt: 1 }}>
            <Typography variant="body2" color="text.secondary">
              {t('collection.bulkList.description')}
            </Typography>
            {alreadyListedCount > 0 && (
              <Typography variant="body2" color="warning.main">
                {t('collection.bulkList.alreadyListed', { count: alreadyListedCount })}
              </Typography>
            )}
            {slabsLeftOut > 0 && (
              <Typography variant="body2" color="warning.main">
                {t('collection.bulkList.slabs', { count: slabsLeftOut })}
              </Typography>
            )}
            <SelectField label={t('common.labels.channel')} value={bulkChannel} onChange={(e) => setBulkChannel(e.target.value)}>
              {(['Manual', 'TcgPlayer', 'Ebay'] as const).map((c) => (
                <MenuItem key={c} value={c}>{t(`common.channels.${c}`)}</MenuItem>
              ))}
            </SelectField>
            <TextField label={t('common.labels.note')} value={bulkNote} onChange={(e) => setBulkNote(e.target.value)} multiline minRows={2} />
            {bulkList.error && <Typography color="error" variant="body2">{(bulkList.error as Error).message}</Typography>}
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setBulkListOpen(false)}>{t('common.actions.cancel')}</Button>
          <Button variant="contained" disabled={bulkList.isPending || !selectedListItems.length} onClick={() => bulkList.mutate()}>
            {bulkList.isPending ? t('collection.bulkList.listing') : t('collection.listForSale')}
          </Button>
        </DialogActions>
      </Dialog>
    </>
  );
}
