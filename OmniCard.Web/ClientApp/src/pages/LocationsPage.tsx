import { useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { TFunction } from 'i18next';
import { Link as RouterLink } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  ButtonBase,
  Chip,
  CircularProgress,
  Collapse,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  IconButton,
  Link,
  Menu,
  MenuItem,
  Paper,
  Stack,
  Switch,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import { DataGrid, type GridColDef } from '@mui/x-data-grid';
import AddIcon from '@mui/icons-material/Add';
import MoreVertIcon from '@mui/icons-material/MoreVert';
import ExpandMoreIcon from '@mui/icons-material/ExpandMore';
import ChevronRightIcon from '@mui/icons-material/ChevronRight';
import LockOutlinedIcon from '@mui/icons-material/LockOutlined';
import DoNotDisturbOnOutlinedIcon from '@mui/icons-material/DoNotDisturbOnOutlined';
import LinkIcon from '@mui/icons-material/Link';
import ChecklistIcon from '@mui/icons-material/Checklist';
import ArrowDropDownIcon from '@mui/icons-material/ArrowDropDown';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import HistoryIcon from '@mui/icons-material/History';

const COLLAPSED_KEY = 'omnicard.locations.collapsed';
const HIDE_EMPTY_KEY = 'omnicard.locations.hideEmpty';
import { api, ApiError } from '../api/client';
import type { LocationSummaryDto, SetInfoDto, SiteDto } from '../api/types';
import { useSites } from '../context/useSites';
import { useSite } from '../context/SiteContext';
import { ALL_SITES, SiteSelect, type SiteFilterValue } from '../components/SiteSelect';
import { useGame } from '../context/GameContext';
import { useFormatters } from '../i18n/format';
import { SearchBox } from '../components/SearchBox';

import { groupLocations, typeNameOf, type LocationGroup } from '../lib/locationGroups';
import { useLocationTypes } from '../lib/useLocationTypes';
import { ChangeLocationTypeDialog } from '../components/dialogs/ChangeLocationTypeDialog';
import { isDeckBoxType } from '../lib/locationTypes';
import { DeckBoxGamePicker } from '../components/DeckBoxGamePicker';
import { DeckBoxGameBanner } from '../components/DeckBoxGameBanner';
import { DeckBoxGameDialog } from '../components/dialogs/DeckBoxGameDialog';
import { LocationCardFilterDialog } from '../components/dialogs/LocationCardFilterDialog';
import { SetMultiSelect } from '../components/SetMultiSelect';
import { IgnoredLocationsDialog } from '../components/dialogs/IgnoredLocationsDialog';
import {
  BulkDeleteLocationsDialog,
  BulkGameSetsDialog,
  BulkMoveSiteDialog,
} from '../components/dialogs/BulkLocationDialogs';
import { MergeLocationsDialog } from '../components/dialogs/MergeLocationsDialog';
import { LANE_TYPES } from '../components/LocationCardFilterPanel';
import CallMergeIcon from '@mui/icons-material/CallMerge';
import type { LocationBulkResultDto } from '../api/types';
import { usePermissions } from '../context/usePermissions';
import { useIsPhone } from '../lib/responsive';

import { SelectField } from '../components/SelectField';
import { departmentCounts, showsCards, showsProducts } from '../lib/locationDepartments';
import { GameSelector } from '../components/GameSelector';
// The columns a phone keeps: the location, how many cards (or search matches) and other items it holds, and the cards' value.
const PHONE_COLUMNS: Record<string, { width?: number; minWidth?: number }> = {
  name: { minWidth: 120 },
  matchCount: { width: 80 },
  cardCount: { width: 64 },
  productCount: { width: 64 },
  totalMarketValue: { width: 96 },
};

function AddLocationBar({ onAdded, siteFilter }: { onAdded: () => void; siteFilter: SiteFilterValue }) {
  const { t } = useTranslation();
  const { writable, defaultSite } = useSites();
  // New locations go into the filtered site when the user can write there, else the default site.
  const preferredSite =
    siteFilter !== ALL_SITES && writable.some((s) => s.id === siteFilter) ? siteFilter : defaultSite?.id;
  const [siteChoice, setSiteChoice] = useState<number | undefined>(undefined);
  const siteId = siteChoice ?? preferredSite;
  const [name, setName] = useState('');
  const { offered } = useLocationTypes();
  const [typeId, setTypeId] = useState<number | null>(null);
  const chosen =
    offered.find((lt) => lt.id === typeId) ?? offered.find((lt) => lt.isBuiltIn && lt.kind === 'Box') ?? offered[0];
  const type = chosen?.kind ?? 'Box';
  const [game, setGame] = useState('');
  const [deckTypeId, setDeckTypeId] = useState<number | null>(null);
  const [defaultSets, setDefaultSets] = useState<SetInfoDto[]>([]);

  const isDeckBox = isDeckBoxType(type);
  const trimmed = name.trim();
  const nameCheck = useQuery({
    // A name only has to be unique for its game (or no game) within its site.
    queryKey: ['loc-name-available', trimmed, game, siteId],
    queryFn: () => api.locationNameAvailable(trimmed, { game, siteId }),
    enabled: trimmed.length > 0,
  });
  const taken = trimmed.length > 0 && nameCheck.data?.available === false;
  const needsGame = isDeckBox && game.length === 0;

  const create = useMutation({
    mutationFn: () =>
      api.locationCreate({
        name: trimmed,
        type,
        typeId: chosen?.id,
        // Any type may be fixed to a game ("" = any game); a deck box must be.
        game: game || null,
        deckTypeId: isDeckBox ? deckTypeId : null,
        siteId: siteId ?? null,
        defaultSets: game ? defaultSets.map((s) => s.setCode) : null,
      }),
    onSuccess: () => {
      setName('');
      setGame('');
      setDeckTypeId(null);
      setDefaultSets([]);
      onAdded();
    },
  });

  return (
    <Stack direction="row" spacing={1} alignItems="flex-start" flexWrap="wrap" useFlexGap>
      {writable.length > 1 && (
        <SiteSelect
          sites={writable}
          value={siteId ?? writable[0].id}
          onChange={(v) => v !== ALL_SITES && setSiteChoice(v)}
          label={t('locations.sites.createIn')}
          sx={{ width: 220 }}
        />
      )}
      <TextField
        size="small"
        label={t('locations.addBar.nameLabel')}
        value={name}
        onChange={(e) => setName(e.target.value)}
        error={taken}
        helperText={taken ? t('locations.addBar.nameTaken') : ' '}
        sx={{ width: 260 }}
      />
      <SelectField
        size="small"
        label={t('common.labels.type')}
        value={chosen?.id ?? ''}
        onChange={(e) => setTypeId(Number(e.target.value))}
        sx={{ width: 180 }}
      >
        {offered.map((lt) => (
          <MenuItem key={lt.id} value={lt.id}>
            {lt.name}
          </MenuItem>
        ))}
      </SelectField>
      {isDeckBox ? (
        <DeckBoxGamePicker
          game={game}
          deckTypeId={deckTypeId}
          onGameChange={(g) => {
            setGame(g);
            setDefaultSets([]);
          }}
          onDeckTypeChange={setDeckTypeId}
        />
      ) : (
        <GameSelector
          size="small"
          label={t('common.labels.game')}
          value={game}
          onChange={(v) => {
            setGame(v);
            setDefaultSets([]);
          }}
          helperText=" "
          sx={{ width: 200 }}
          options={[{ value: '', label: t('locations.cardFilter.anyGame'), italic: true }]}
        />
      )}
      {game && (
        <SetMultiSelect
          game={game}
          value={defaultSets}
          onChange={setDefaultSets}
          label={t('locations.cardFilter.defaultSets')}
          helperText=" "
          sx={{ width: 260 }}
        />
      )}
      <Button
        variant="contained"
        startIcon={<AddIcon />}
        disabled={!chosen || trimmed.length === 0 || taken || needsGame || create.isPending}
        onClick={() => create.mutate()}
        sx={{ mt: 0.5 }}
      >
        {t('common.actions.add')}
      </Button>
      {create.error instanceof ApiError && (
        <Alert severity="error" sx={{ py: 0 }}>
          {create.error.message}
        </Alert>
      )}
    </Stack>
  );
}

/** Move a location (and all its cards) to another site the user can write to. */
function MoveToSiteDialog({
  loc,
  sites,
  onClose,
  onMoved,
}: {
  loc: LocationSummaryDto;
  sites: SiteDto[];
  onClose: () => void;
  onMoved: () => void;
}) {
  const { t } = useTranslation();
  const targets = sites.filter((s) => s.id !== loc.siteId);
  const [target, setTarget] = useState<number | undefined>(targets[0]?.id);
  const move = useMutation({
    mutationFn: () => api.locationSetSite(loc.id, target!),
    onSuccess: () => {
      onMoved();
      onClose();
    },
  });
  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>{t('locations.sites.moveTitle', { name: loc.name })}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <Typography variant="body2" color="text.secondary">
            {t('locations.sites.moveHelp', { site: loc.siteName ?? '' })}
          </Typography>
          {target !== undefined && (
            <SiteSelect
              sites={targets}
              value={target}
              onChange={(v) => v !== ALL_SITES && setTarget(v)}
              label={t('locations.sites.moveTo')}
            />
          )}
          {move.error instanceof ApiError && <Alert severity="error">{move.error.message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button
          variant="contained"
          disabled={target === undefined || move.isPending}
          onClick={() => move.mutate()}
        >
          {t('locations.sites.move')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

function LocationMenu({ loc, onChanged }: { loc: LocationSummaryDto; onChanged: () => void }) {
  const { t } = useTranslation();
  const { writable } = useSites();
  const [anchor, setAnchor] = useState<null | HTMLElement>(null);
  const [editingDeckBox, setEditingDeckBox] = useState(false);
  const [editingFilter, setEditingFilter] = useState(false);
  const [movingSite, setMovingSite] = useState(false);
  const [changingType, setChangingType] = useState(false);
  const { can } = usePermissions();
  const canMoveSite = !loc.isSystem && writable.some((s) => s.id !== loc.siteId);
  const close = () => setAnchor(null);
  const isDeckBox = loc.type === 'Deck Box';

  const rename = useMutation({
    mutationFn: (name: string) => api.locationRename(loc.id, name),
    onSuccess: onChanged,
  });
  const remove = useMutation({
    mutationFn: (moveToBulk: boolean) => api.locationDelete(loc.id, moveToBulk),
    onSuccess: onChanged,
  });
  const toggleAlways = useMutation({
    mutationFn: () => api.locationSetAlwaysAvailable(loc.id, !loc.isAlwaysAvailable),
    onSuccess: onChanged,
  });
  const toggleIgnored = useMutation({
    mutationFn: () => api.locationsSetIgnoredForLists([loc.id], !loc.ignoredForLists),
    onSuccess: onChanged,
  });

  // Read-only site: the location is visible but none of its actions apply.
  if (!loc.canWrite)
    return (
      <Tooltip title={t('locations.sites.readOnlyTooltip', { site: loc.siteName ?? '' })}>
        <LockOutlinedIcon fontSize="small" sx={{ color: 'text.disabled' }} />
      </Tooltip>
    );

  return (
    <>
      <IconButton size="small" onClick={(e) => setAnchor(e.currentTarget)}>
        <MoreVertIcon fontSize="small" />
      </IconButton>
      <Menu anchorEl={anchor} open={!!anchor} onClose={close}>
        <MenuItem
          onClick={() => {
            close();
            const name = prompt(t('locations.menu.renamePrompt'), loc.name);
            if (name && name.trim() && name.trim() !== loc.name) rename.mutate(name.trim());
          }}
        >
          {t('locations.menu.rename')}
        </MenuItem>
        {isDeckBox && (
          <MenuItem
            onClick={() => {
              close();
              setEditingDeckBox(true);
            }}
          >
            {t('locations.menu.gameDeckType')}
          </MenuItem>
        )}
        {!loc.isSystem && (
          <MenuItem
            onClick={() => {
              close();
              setEditingFilter(true);
            }}
          >
            {isDeckBox ? t('locations.menu.defaultSets') : t('locations.menu.gameSets')}
          </MenuItem>
        )}
        {!loc.isSystem && can('locations.edit') && (
          <MenuItem
            onClick={() => {
              close();
              setChangingType(true);
            }}
          >
            {t('locations.menu.changeType')}
          </MenuItem>
        )}
        {canMoveSite && (
          <MenuItem
            onClick={() => {
              close();
              setMovingSite(true);
            }}
          >
            {t('locations.sites.moveMenu')}
          </MenuItem>
        )}
        <MenuItem
          disabled={loc.isSystem}
          onClick={() => {
            close();
            toggleAlways.mutate();
          }}
        >
          {loc.isAlwaysAvailable
            ? t('locations.menu.unsetAlwaysAvailable')
            : t('locations.menu.setAlwaysAvailable')}
        </MenuItem>
        <MenuItem
          onClick={() => {
            close();
            toggleIgnored.mutate();
          }}
        >
          {loc.ignoredForLists ? t('locations.menu.stopIgnoring') : t('locations.menu.ignoreForLists')}
        </MenuItem>
        <MenuItem
          disabled={loc.isSystem}
          onClick={() => {
            close();
            if (!confirm(t('locations.menu.deleteConfirm', { name: loc.name }))) return;
            const moveToBulk = confirm(t('locations.menu.moveToBulkConfirm'));
            remove.mutate(moveToBulk);
          }}
        >
          {t('locations.menu.delete')}
        </MenuItem>
      </Menu>
      {isDeckBox && (
        <DeckBoxGameDialog
          open={editingDeckBox}
          deckBoxId={loc.id}
          deckBoxName={loc.name}
          initialGame={loc.game}
          initialDeckTypeId={loc.deckTypeId}
          onClose={() => setEditingDeckBox(false)}
          onSaved={onChanged}
        />
      )}
      {editingFilter && (
        <LocationCardFilterDialog open loc={loc} onClose={() => setEditingFilter(false)} onSaved={onChanged} />
      )}
      {changingType && <ChangeLocationTypeDialog loc={loc} onClose={() => setChangingType(false)} onSaved={onChanged} />}
      {movingSite && (
        <MoveToSiteDialog loc={loc} sites={writable} onClose={() => setMovingSite(false)} onMoved={onChanged} />
      )}
    </>
  );
}

const locationHref = (loc: LocationSummaryDto) =>
  loc.type === 'Binder' && showsCards(loc) ? `/binder/${loc.id}` : `/location/${loc.id}`;

function buildColumns(
  onChanged: () => void,
  gameLabel: (id: string) => string,
  t: TFunction,
  fmt: ReturnType<typeof useFormatters>,
  showSite: boolean,
  /** Matching cards per location id while a search is active, else null (no Matches column). */
  matchCounts: Map<number, number> | null,
): GridColDef<LocationSummaryDto>[] {
  const num = (n: number) => fmt.number(n);
  const money = (n: number) => fmt.money(n);
  const matchColumn: GridColDef<LocationSummaryDto>[] = matchCounts
    ? [
        {
          field: 'matchCount',
          headerName: t('locations.search.matchesColumn'),
          width: 100,
          align: 'right',
          headerAlign: 'right',
          valueGetter: (_v, row) => matchCounts.get(row.id) ?? 0,
          valueFormatter: (v: number) => num(v),
        },
      ]
    : [];
  const siteColumn: GridColDef<LocationSummaryDto>[] = showSite
    ? [
        {
          field: 'siteName',
          headerName: t('locations.sites.column'),
          width: 170,
          renderCell: (p) => (
            <Stack direction="row" spacing={0.5} alignItems="center" sx={{ height: '100%' }}>
              <Typography variant="body2" noWrap>
                {p.row.siteName}
              </Typography>
              {!p.row.canWrite && <LockOutlinedIcon sx={{ fontSize: 14, color: 'text.disabled' }} />}
            </Stack>
          ),
        },
      ]
    : [];
  return [
    {
      field: 'name',
      headerName: t('common.labels.name'),
      flex: 2,
      minWidth: 200,
      renderCell: (p) => (
        <Stack direction="row" spacing={0.75} alignItems="center" sx={{ height: '100%', minWidth: 0 }}>
          <Link component={RouterLink} to={locationHref(p.row)} underline="hover" noWrap>
            {p.row.name}
          </Link>
          {p.row.sourceUrl && (
            <Tooltip title={t('locations.deckLinkTooltip', { source: p.row.sourceName ?? p.row.sourceUrl })}>
              <IconButton
                size="small"
                component="a"
                href={p.row.sourceUrl}
                target="_blank"
                rel="noopener noreferrer"
                aria-label={t('locations.deckLinkTooltip', { source: p.row.sourceName ?? p.row.sourceUrl })}
                onClick={(e) => e.stopPropagation()}
                sx={{ p: 0.25 }}
              >
                <LinkIcon fontSize="small" color="primary" />
              </IconButton>
            </Tooltip>
          )}
          {p.row.ignoredForLists && (
            <Tooltip title={t('locations.ignored.rowTooltip')}>
              <Chip
                size="small"
                variant="outlined"
                color="warning"
                icon={<DoNotDisturbOnOutlinedIcon />}
                label={t('locations.ignored.chip')}
                sx={{ height: 20, fontSize: 11 }}
              />
            </Tooltip>
          )}
        </Stack>
      ),
    },
    ...siteColumn,
    {
      field: 'type',
      headerName: t('common.labels.type'),
      width: 180,
      renderCell: (p) => {
        // A box split into lanes shows its lane count, and its lanes' games under it.
        if (p.row.lanes?.length >= 2) {
          const games = [...new Set(p.row.lanes.map((l) => l.game))];
          return (
            <Stack spacing={0} sx={{ lineHeight: 1.2 }}>
              <Typography variant="body2" noWrap>
                {`${typeNameOf(p.row)} · ${t('locations.lanes.count', { count: p.row.lanes.length, countText: num(p.row.lanes.length) })}`}
              </Typography>
              {games.some((g) => g) && (
                <Typography variant="caption" color="text.secondary" noWrap>
                  {games.map((g) => (g ? gameLabel(g) : t('locations.cardFilter.anyGame'))).join(', ')}
                </Typography>
              )}
            </Stack>
          );
        }
        // A location fixed to a game shows it under the type; deck boxes add their deck type.
        if (p.row.game || (p.row.type === 'Deck Box' && p.row.deckTypeName)) {
          const bits =
            p.row.type === 'Deck Box'
              ? [p.row.deckTypeName, typeNameOf(p.row)].filter(Boolean).join(' · ')
              : typeNameOf(p.row);
          return (
            <Stack spacing={0} sx={{ lineHeight: 1.2 }}>
              <Typography variant="body2" noWrap>
                {bits}
              </Typography>
              {p.row.game && (
                <Typography variant="caption" color="text.secondary" noWrap>
                  {gameLabel(p.row.game)}
                </Typography>
              )}
            </Stack>
          );
        }
        return typeNameOf(p.row);
      },
    },
    ...matchColumn,
    {
      field: 'cardCount',
      headerName: t('locations.columns.cards'),
      width: 90,
      align: 'right',
      headerAlign: 'right',
      // A dash, not 0, where the location's type doesn't take single cards.
      valueGetter: (v: number, row) => (showsCards(row) ? v : null),
      valueFormatter: (v: number | null) => (v == null ? '—' : num(v)),
    },
    {
      field: 'uniquePrintCount',
      headerName: t('locations.columns.unique'),
      width: 90,
      align: 'right',
      headerAlign: 'right',
      valueGetter: (v: number, row) => (showsCards(row) ? v : null),
      valueFormatter: (v: number | null) => (v == null ? '—' : num(v)),
    },
    {
      field: 'productCount',
      headerName: t('locations.columns.otherItems'),
      description: t('locations.columns.otherItemsHelp'),
      width: 110,
      align: 'right',
      headerAlign: 'right',
      renderCell: (p) =>
        p.row.productCount > 0 ? (
          <Tooltip describeChild title={departmentCounts(p.row, t, fmt)}>
            {/* The location's own page lists them, also for a binder (whose name opens the binder view). */}
            <Link component={RouterLink} to={`/location/${p.row.id}`} underline="hover">
              {num(p.row.productCount)}
            </Link>
          </Tooltip>
        ) : showsProducts(p.row) ? (
          num(0)
        ) : (
          '—'
        ),
    },
    {
      field: 'totalMarketValue',
      description: t('locations.columns.cardsOnly'),
      headerName: t('locations.columns.market'),
      width: 120,
      align: 'right',
      headerAlign: 'right',
      valueGetter: (v: number, row) => (showsCards(row) ? v : null),
      valueFormatter: (v: number | null) => (v == null ? '—' : money(v)),
    },
    {
      field: 'totalPurchaseCost',
      description: t('locations.columns.cardsOnly'),
      headerName: t('locations.columns.cost'),
      width: 120,
      align: 'right',
      headerAlign: 'right',
      valueGetter: (v: number, row) => (showsCards(row) ? v : null),
      valueFormatter: (v: number | null) => (v == null ? '—' : money(v)),
    },
    {
      field: 'priceDelta',
      description: t('locations.columns.cardsOnly'),
      headerName: 'Δ',
      width: 130,
      align: 'right',
      headerAlign: 'right',
      valueGetter: (v: number, row) => (showsCards(row) ? v : null),
      renderCell: (p) => {
        if (!showsCards(p.row)) return '—';
        const d = p.row.priceDelta;
        const color = d > 0 ? 'success.main' : d < 0 ? 'error.main' : 'text.secondary';
        const sign = d > 0 ? '+' : '';
        return (
          <Typography variant="body2" sx={{ color }}>
            {sign}
            {money(d)} ({sign}
            {fmt.number(p.row.priceDeltaPercent, { maximumFractionDigits: 0 })}%)
          </Typography>
        );
      },
    },
    {
      field: 'actions',
      headerName: '',
      width: 56,
      sortable: false,
      filterable: false,
      align: 'center',
      renderCell: (p) => <LocationMenu loc={p.row} onChanged={onChanged} />,
    },
  ];
}

type BulkDialog = 'gameSets' | 'site' | 'delete' | 'merge' | null;

/**
 * The actions for the locations ticked in selection mode. Bulk is ticked like any location (so it can be
 * ignored for lists) but left out of the actions it can't take: a game, a site move, always-available, delete.
 */
function BulkSelectionBar({
  selected,
  totalShown,
  onSelectAll,
  onClear,
  onDone,
  onChanged,
}: {
  selected: LocationSummaryDto[];
  totalShown: number;
  onSelectAll: () => void;
  onClear: () => void;
  onDone: () => void;
  onChanged: (message: string) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { can } = usePermissions();
  const { writable } = useSites();
  const [dialog, setDialog] = useState<BulkDialog>(null);
  const [flagsAnchor, setFlagsAnchor] = useState<null | HTMLElement>(null);
  const editable = selected.filter((l) => !l.isSystem);
  const bulkLeftOut = editable.length < selected.length;
  const canEdit = can('locations.edit');
  const canDelete = can('locations.delete');
  // Merge folds 2+ boxes / display cases of one site (all writable) into one location with lanes.
  const mergeable =
    selected.length >= 2 &&
    selected.every((l) => LANE_TYPES.includes(l.type) && !l.isSystem && l.canWrite !== false) &&
    new Set(selected.map((l) => l.siteId)).size === 1;

  const summarize = (r: LocationBulkResultDto) =>
    r.unchanged > 0
      ? t('locations.bulk.resultWithUnchanged', {
          count: r.changed,
          countText: fmt.number(r.changed),
          unchangedText: fmt.number(r.unchanged),
        })
      : t('locations.bulk.result', { count: r.changed, countText: fmt.number(r.changed) });

  const flag = useMutation({
    mutationFn: (op: { kind: 'always' | 'ignore'; value: boolean }) =>
      op.kind === 'always'
        ? api.locationsBulkSetAlwaysAvailable(editable.map((l) => l.id), op.value)
        : api.locationsSetIgnoredForLists(selected.map((l) => l.id), op.value),
    onSuccess: (r) => onChanged(r ? summarize(r) : ''),
  });

  return (
    <Paper
      variant="outlined"
      sx={{ p: 1, position: 'sticky', top: { xs: 56, sm: 64 }, zIndex: 3, bgcolor: 'background.paper' }}
    >
      <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
        <Typography variant="body2" fontWeight={500} sx={{ px: 1 }}>
          {t('locations.bulk.selectedCount', { count: selected.length, countText: fmt.number(selected.length) })}
        </Typography>
        <Button size="small" onClick={onSelectAll} disabled={selected.length === totalShown}>
          {t('locations.bulk.selectAll')}
        </Button>
        <Button size="small" onClick={onClear} disabled={selected.length === 0}>
          {t('locations.bulk.clear')}
        </Button>
        {canEdit && (
          <>
            <Button size="small" variant="outlined" disabled={editable.length === 0} onClick={() => setDialog('gameSets')}>
              {t('locations.menu.gameSets')}
            </Button>
            {writable.length > 1 && (
              <Button size="small" variant="outlined" disabled={editable.length === 0} onClick={() => setDialog('site')}>
                {t('locations.sites.moveMenu')}
              </Button>
            )}
            <Button
              size="small"
              variant="outlined"
              endIcon={<ArrowDropDownIcon />}
              disabled={selected.length === 0 || flag.isPending}
              onClick={(e) => setFlagsAnchor(e.currentTarget)}
            >
              {t('locations.bulk.flags')}
            </Button>
            <Menu anchorEl={flagsAnchor} open={!!flagsAnchor} onClose={() => setFlagsAnchor(null)}>
              {(
                [
                  ['always', true, 'locations.menu.setAlwaysAvailable'],
                  ['always', false, 'locations.menu.unsetAlwaysAvailable'],
                  ['ignore', true, 'locations.menu.ignoreForLists'],
                  ['ignore', false, 'locations.menu.stopIgnoring'],
                ] as const
              ).map(([kind, value, label]) => (
                <MenuItem
                  key={`${kind}-${value}`}
                  disabled={kind === 'always' && editable.length === 0}
                  onClick={() => {
                    setFlagsAnchor(null);
                    flag.mutate({ kind, value });
                  }}
                >
                  {t(label)}
                </MenuItem>
              ))}
            </Menu>
          </>
        )}
        {canEdit && canDelete && (
          <Tooltip title={mergeable ? '' : t('locations.merge.needs')}>
            <span>
              <Button
                size="small"
                variant="outlined"
                startIcon={<CallMergeIcon />}
                disabled={!mergeable}
                onClick={() => setDialog('merge')}
              >
                {t('locations.merge.button')}
              </Button>
            </span>
          </Tooltip>
        )}
        {canDelete && (
          <Button
            size="small"
            variant="outlined"
            color="error"
            startIcon={<DeleteOutlineIcon />}
            disabled={editable.length === 0}
            onClick={() => setDialog('delete')}
          >
            {t('locations.menu.delete')}
          </Button>
        )}
        <Box sx={{ flexGrow: 1 }} />
        <Button size="small" variant="contained" onClick={onDone}>
          {t('locations.bulk.done')}
        </Button>
      </Stack>
      {bulkLeftOut && selected.length > 0 && (
        <Typography variant="caption" color="text.secondary" sx={{ px: 1, display: 'block' }}>
          {t('locations.bulk.bulkLeftOut')}
        </Typography>
      )}
      {flag.isError && (
        <Alert severity="error" sx={{ mt: 1 }}>
          {(flag.error as Error).message}
        </Alert>
      )}
      {dialog === 'gameSets' && (
        <BulkGameSetsDialog locs={editable} onClose={() => setDialog(null)} onDone={(r) => onChanged(summarize(r))} />
      )}
      {dialog === 'site' && (
        <BulkMoveSiteDialog
          locs={editable}
          sites={writable}
          onClose={() => setDialog(null)}
          onDone={(r) => onChanged(summarize(r))}
        />
      )}
      {dialog === 'merge' && (
        <MergeLocationsDialog
          locs={selected}
          onClose={() => setDialog(null)}
          onDone={(message) => {
            onClear();
            onChanged(message);
          }}
        />
      )}
      {dialog === 'delete' && (
        <BulkDeleteLocationsDialog
          locs={editable}
          onClose={() => setDialog(null)}
          onDone={(message) => {
            onClear();
            onChanged(message);
          }}
        />
      )}
    </Paper>
  );
}

export function LocationsPage() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { game } = useGame();
  const qc = useQueryClient();
  const { multiSite } = useSites();

  // The top bar's site: "All Sites" (every site the user can read) or one specific site.
  const { siteId } = useSite();
  const effectiveSite: SiteFilterValue = siteId ?? ALL_SITES;

  const { data, isLoading } = useQuery({
    queryKey: ['locations', game, siteId],
    queryFn: () => api.locations(game, siteId),
  });
  const games = useQuery({ queryKey: ['games'], queryFn: () => api.games() });
  const gameLabel = useMemo(() => {
    const map = new Map((games.data ?? []).map((g) => [g.id, g.displayName]));
    return (id: string) => map.get(id) ?? id;
  }, [games.data]);

  const refresh = () => {
    qc.invalidateQueries({ queryKey: ['locations'] });
    qc.invalidateQueries({ queryKey: ['sites'] }); // location counts per site
  };

  const [ignoredOpen, setIgnoredOpen] = useState(false);
  const [hideEmpty, setHideEmpty] = useState<boolean>(
    () => localStorage.getItem(HIDE_EMPTY_KEY) === '1',
  );
  const toggleHideEmpty = (value: boolean) => {
    setHideEmpty(value);
    localStorage.setItem(HIDE_EMPTY_KEY, value ? '1' : '0');
  };

  // Card search: the box text vs. the submitted query (Enter), as on the Collection page. While a
  // query is active only locations holding at least one matching card are shown.
  const [searchText, setSearchText] = useState('');
  const [activeQuery, setActiveQuery] = useState('');
  const searching = activeQuery.length > 0;
  const matches = useQuery({
    queryKey: ['locations', 'search-matches', game, siteId, activeQuery],
    queryFn: () => api.locationSearchMatches(activeQuery, game, siteId),
    enabled: searching,
  });
  const matchCounts = useMemo(
    () => (searching && matches.data ? new Map(matches.data.map((m) => [m.locationId, m.matchCount])) : null),
    [searching, matches.data],
  );
  const clearSearch = () => {
    setSearchText('');
    setActiveQuery('');
  };

  const groups = useMemo(() => {
    if (!data) return [];
    const all = groupLocations(data);
    // A search keeps only locations with a match (which implies non-empty); otherwise "hide empty"
    // drops locations with no cards from the selected game and no other items. Groups left empty are dropped either way.
    const keep = matchCounts
      ? (loc: LocationSummaryDto) => matchCounts.has(loc.id)
      : hideEmpty
        ? (loc: LocationSummaryDto) => loc.cardCount > 0 || loc.productCount > 0
        : null;
    if (!keep) return all;
    return all
      .map((g) => ({ ...g, items: g.items.filter(keep) }))
      .filter((g) => g.items.length > 0);
  }, [data, hideEmpty, matchCounts]);
  const matchedLocations = groups.reduce((n, g) => n + g.items.length, 0);

  // Selection mode: tick locations across every group, then act on them together. Only locations still on
  // the page stay ticked, so a filter/search change can never leave hidden locations in a bulk action.
  const { can, isAdmin } = usePermissions();
  const canBulk = can('locations.edit') || can('locations.delete');
  const [selecting, setSelecting] = useState(false);
  const [selected, setSelected] = useState<Set<number>>(new Set());
  const [bulkMessage, setBulkMessage] = useState<string | null>(null);
  const shown = useMemo(() => groups.flatMap((g) => g.items).filter((l) => l.canWrite), [groups]);
  const shownKey = shown.map((l) => l.id).join(',');
  useEffect(() => {
    const ids = new Set(shown.map((l) => l.id));
    setSelected((prev) => {
      const next = new Set([...prev].filter((id) => ids.has(id)));
      return next.size === prev.size ? prev : next;
    });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [shownKey]);
  const selectedLocs = shown.filter((l) => selected.has(l.id));
  const stopSelecting = () => {
    setSelecting(false);
    setSelected(new Set());
  };
  const showSiteColumn = multiSite && effectiveSite === ALL_SITES;
  const isPhone = useIsPhone();
  const [addOpen, setAddOpen] = useState(false);
  const columns = useMemo(() => {
    const all = buildColumns(refresh, gameLabel, t, fmt, showSiteColumn, matchCounts);
    return isPhone
      ? all
          .filter((c) => c.field in PHONE_COLUMNS)
          .map((c) => ({
            ...c,
            ...PHONE_COLUMNS[c.field],
            ...(c.field === 'productCount' ? { headerName: t('locations.columns.otherItemsShort') } : {}),
          }))
      : all;
  }, [gameLabel, t, fmt, showSiteColumn, matchCounts, isPhone]);

  const headingFor = (g: LocationGroup) =>
    g.key === '__always__'
      ? t('locations.groups.alwaysAvailable')
      : t(`locations.groups.headings.${g.key}`, { defaultValue: g.heading });

  const [collapsed, setCollapsed] = useState<Set<string>>(() => {
    try {
      return new Set<string>(JSON.parse(localStorage.getItem(COLLAPSED_KEY) ?? '[]'));
    } catch {
      return new Set<string>();
    }
  });
  const toggle = (key: string) =>
    setCollapsed((prev) => {
      const next = new Set(prev);
      if (next.has(key)) next.delete(key);
      else next.add(key);
      localStorage.setItem(COLLAPSED_KEY, JSON.stringify([...next]));
      return next;
    });

  return (
    <Stack spacing={{ xs: 2, sm: 3 }}>
      <Typography variant="h4">{t('locations.title')}</Typography>
      <DeckBoxGameBanner onResolved={refresh} />
      {/* On a phone the add form waits behind a button, so the locations come first. */}
      {isPhone && !addOpen ? (
        <Button variant="outlined" startIcon={<AddIcon />} onClick={() => setAddOpen(true)} sx={{ alignSelf: 'flex-start' }}>
          {t('locations.newLocation')}
        </Button>
      ) : (
        <AddLocationBar onAdded={refresh} siteFilter={effectiveSite} />
      )}
      <Stack direction="row" spacing={2} alignItems="center" flexWrap="wrap" useFlexGap>
        <FormControlLabel
          control={
            <Switch
              checked={hideEmpty}
              onChange={(e) => toggleHideEmpty(e.target.checked)}
              size="small"
            />
          }
          label={t('locations.hideEmpty')}
        />
        <Tooltip title={t('locations.ignored.buttonTooltip')}>
          <Button size="small" startIcon={<DoNotDisturbOnOutlinedIcon />} onClick={() => setIgnoredOpen(true)}>
            {t('locations.ignored.button')}
          </Button>
        </Tooltip>
        {isAdmin && (
          <Button size="small" startIcon={<HistoryIcon />} component={RouterLink} to="/locations/movements">
            {t('locations.movements.title')}
          </Button>
        )}
        {canBulk && !selecting && (
          <Tooltip title={t('locations.bulk.selectTooltip')}>
            <Button size="small" startIcon={<ChecklistIcon />} onClick={() => setSelecting(true)}>
              {t('locations.bulk.select')}
            </Button>
          </Tooltip>
        )}
      </Stack>
      {bulkMessage && (
        <Alert severity="success" onClose={() => setBulkMessage(null)}>
          {bulkMessage}
        </Alert>
      )}
      {selecting && (
        <BulkSelectionBar
          selected={selectedLocs}
          totalShown={shown.length}
          onSelectAll={() => setSelected(new Set(shown.map((l) => l.id)))}
          onClear={() => setSelected(new Set())}
          onDone={stopSelecting}
          onChanged={(message) => {
            setBulkMessage(message || null);
            refresh();
          }}
        />
      )}
      <IgnoredLocationsDialog open={ignoredOpen} onClose={() => setIgnoredOpen(false)} onSaved={refresh} />
      <Stack spacing={1}>
        <Typography variant="body2" color="text.secondary">
          {t('locations.search.help')}
        </Typography>
        <SearchBox
          value={searchText}
          onChange={setSearchText}
          onSubmit={(q) => setActiveQuery(q.trim())}
        />
        {searching && matches.error instanceof ApiError && (
          <Alert severity="error">{matches.error.message}</Alert>
        )}
        {matchCounts && data && (
          <Stack direction="row" spacing={1} alignItems="center">
            <Typography variant="body2" color="text.secondary">
              {matchedLocations === 0
                ? t('locations.search.none', { query: activeQuery })
                : t('locations.search.summary', { count: matchedLocations, query: activeQuery })}
            </Typography>
            <Button size="small" onClick={clearSearch}>
              {t('locations.search.clear')}
            </Button>
          </Stack>
        )}
      </Stack>
      {isLoading || !data || (searching && matches.isLoading) ? (
        <CircularProgress />
      ) : (
        groups.map((group) => {
          const isCollapsed = collapsed.has(group.key);
          return (
            <Stack key={group.key} spacing={1.5}>
              <ButtonBase
                onClick={() => toggle(group.key)}
                sx={{ justifyContent: 'flex-start', borderRadius: 1, py: 0.5, px: 0.5, width: 'fit-content' }}
              >
                {isCollapsed ? (
                  <ChevronRightIcon fontSize="small" sx={{ color: 'text.secondary' }} />
                ) : (
                  <ExpandMoreIcon fontSize="small" sx={{ color: 'text.secondary' }} />
                )}
                <Typography variant="overline" color="text.secondary">
                  {headingFor(group)} · {fmt.number(group.items.length)}
                </Typography>
              </ButtonBase>
              <Collapse in={!isCollapsed} unmountOnExit>
                <DataGrid
                  rows={group.items}
                  columns={columns}
                  getRowId={(r) => r.id}
                  density="compact"
                  autoHeight
                  hideFooter
                  disableRowSelectionOnClick
                  checkboxSelection={selecting}
                  isRowSelectable={(p) => p.row.canWrite}
                  rowSelectionModel={selecting ? group.items.filter((l) => selected.has(l.id)).map((l) => l.id) : []}
                  onRowSelectionModelChange={(model) =>
                    setSelected((prev) => {
                      const next = new Set(prev);
                      for (const l of group.items) next.delete(l.id);
                      for (const id of model) next.add(Number(id));
                      return next;
                    })
                  }
                  disableColumnMenu
                  initialState={{ sorting: { sortModel: [{ field: 'name', sort: 'asc' }] } }}
                />
              </Collapse>
            </Stack>
          );
        })
      )}
    </Stack>
  );
}
