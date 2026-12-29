import { useEffect, useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams, useLocation, useNavigate, useSearchParams, Link as RouterLink } from 'react-router-dom';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Box,
  Breadcrumbs,
  Button,
  Chip,
  IconButton,
  Link,
  ListItemIcon,
  ListItemText,
  Menu,
  MenuItem,
  Stack,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import FactCheckIcon from '@mui/icons-material/FactCheck';
import MoreVertIcon from '@mui/icons-material/MoreVert';
import PrintIcon from '@mui/icons-material/Print';
import UploadFileIcon from '@mui/icons-material/UploadFile';
import ViewListIcon from '@mui/icons-material/ViewList';
import ViewColumnIcon from '@mui/icons-material/ViewColumn';
import { api } from '../api/client';
import type { LocationSummaryDto } from '../api/types';
import { useGame } from '../context/GameContext';
import { usePermissions } from '../context/usePermissions';
import { CardTable } from '../components/CardTable';
import { AddCardDialog } from '../components/dialogs/AddCardDialog';
import { LocationImportDialog } from '../components/dialogs/LocationImportDialog';
import { PrintLabelsDialog } from '../components/dialogs/PrintLabelsDialog';
import { AuditSummaryDialog } from '../components/dialogs/AuditSummaryDialog';
import type { AuditReturnState } from './AuditPage';
import { DeckBoxPanel } from '../components/DeckBoxPanel';
import { DeckReturnDialog } from '../components/dialogs/DeckReturnDialog';
import CallSplitIcon from '@mui/icons-material/CallSplit';
import { LocationCardFilterPanel } from '../components/LocationCardFilterPanel';
import { combineQueries, laneQuery, useDefaultSets } from '../components/locationCardFilter';
import { DeckStackView } from '../components/deckstack/DeckStackView';
import { SearchBox } from '../components/SearchBox';
import { LocationProductsPanel } from '../components/locations/LocationProductsPanel';
import { departmentCounts, showsCards } from '../lib/locationDepartments';
import { SavedViewPicker } from '../components/views/SavedViewPicker';
import { useSavedViews } from '../components/views/useSavedViews';
import { useFormatters } from '../i18n/format';
import { useIsPhone } from '../lib/responsive';

export function LocationDetailPage() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { id } = useParams();
  const locationId = Number(id);
  const { game } = useGame();
  const { can } = usePermissions();
  const qc = useQueryClient();
  // Search, sort, columns, table-vs-stacks and grouping all come from the location's saved view.
  const sv = useSavedViews({ page: 'Location', containerId: locationId });
  const [search, setSearch] = useState(sv.state.q);
  useEffect(() => setSearch(sv.state.q), [sv.state.q]);
  const [addOpen, setAddOpen] = useState(false);
  const [importOpen, setImportOpen] = useState(false);
  const [labelsOpen, setLabelsOpen] = useState(false);
  // Deck box: the selected lots being returned to where they came from.
  const [returning, setReturning] = useState<number[] | null>(null);
  // An audit commit returns here with its summary in router state (see AuditPage).
  const location = useLocation();
  const navigate = useNavigate();
  const auditSummary = (location.state as AuditReturnState | null)?.auditSummary ?? null;
  // Clear the state on close so a reload or Back/Forward doesn't reopen the summary.
  const closeAuditSummary = () => navigate(location.pathname + location.search, { replace: true, state: null });
  // Table (flat grid) vs. Stacks (Archidekt-style grouped stacks); location-only.
  const view = sv.state.display ?? 'table';
  const setViewMode = (v: 'table' | 'stacks') => sv.setState({ display: v });

  const locQuery = useQuery({
    queryKey: ['location', locationId],
    queryFn: () => api.location(locationId),
    // Coming from the Locations page, its row says at once what the location takes, so a card table isn't drawn only
    // to disappear.
    placeholderData: () =>
      qc
        .getQueriesData<unknown>({ queryKey: ['locations'] })
        .flatMap(([, rows]) => (Array.isArray(rows) ? (rows as LocationSummaryDto[]) : []))
        .find((l) => l.id === locationId && l.typeId !== undefined),
  });
  const isDeckBox = locQuery.data?.type === 'Deck Box';
  // Locations in a site the user can only view hide every write action (the server enforces it too).
  const canWrite = locQuery.data?.canWrite !== false;
  // A type that doesn't take single cards leaves nothing about cards on the page: its items are the one list.
  const cards = !locQuery.data || showsCards(locQuery.data);
  // A location fixed to a game (every deck box, any binder/box given one) forces it onto the add dialog,
  // which starts on the location's default sets.
  // A box split into lanes can be narrowed to one lane (`?lane=2`, so a lane label's QR code lands there).
  const [searchParams, setSearchParams] = useSearchParams();
  const lanes = locQuery.data?.lanes ?? [];
  const laneParam = searchParams.get('lane');
  const selectedLane =
    lanes.length >= 2 && laneParam != null
      ? lanes.find((l) => l.name.toUpperCase() === laneParam.toUpperCase()) ?? null
      : null;
  const setLane = (name: string | null) =>
    setSearchParams(
      (p) => {
        const next = new URLSearchParams(p);
        if (name) next.set('lane', name);
        else next.delete('lane');
        return next;
      },
      { replace: true },
    );
  const scopeQuery = selectedLane ? laneQuery(selectedLane.name) : '';
  // With a lane chosen, Add card follows that lane's game and sets.
  const fixedGame = (selectedLane ? selectedLane.game : locQuery.data?.game) ?? undefined;
  const defaultSets = useDefaultSets(fixedGame, selectedLane ? selectedLane.defaultSets : locQuery.data?.defaultSets);
  const refresh = () => {
    qc.invalidateQueries({ queryKey: ['location', locationId] });
    qc.invalidateQueries({ queryKey: ['locations'] });
    qc.invalidateQueries({ queryKey: ['location-outside-sets', locationId] });
    qc.invalidateQueries({ queryKey: ['location-lanes', locationId] });
    qc.invalidateQueries({ queryKey: ['collection'] });
  };

  // Header actions besides Add card: outlined buttons, or a ⋮ menu on a phone.
  const isPhone = useIsPhone();
  const [actionsAnchor, setActionsAnchor] = useState<HTMLElement | null>(null);
  const secondaryActions: { key: string; icon: ReactNode; label: string; to?: string; onClick?: () => void }[] = [
    ...(cards && canWrite && can('collection.delete')
      ? [{ key: 'audit', icon: <FactCheckIcon />, label: t('locations.detail.audit'), to: `/audit/${locationId}` }]
      : []),
    ...(cards && can('labels.print')
      ? [{ key: 'labels', icon: <PrintIcon />, label: t('labels.print'), onClick: () => setLabelsOpen(true) }]
      : []),
    ...(cards && canWrite && can('import.run')
      ? [{ key: 'import', icon: <UploadFileIcon />, label: t('common.actions.import'), onClick: () => setImportOpen(true) }]
      : []),
  ];

  return (
    <Stack spacing={2} sx={{ height: { xs: 'auto', sm: 'calc(100vh - 120px)' } }}>
      <Breadcrumbs>
        <Link component={RouterLink} to="/locations">
          {t('locations.title')}
        </Link>
        <Typography color="text.primary">{locQuery.data?.name ?? '…'}</Typography>
      </Breadcrumbs>
      <Stack direction="row" spacing={2} alignItems="center" flexWrap="wrap" useFlexGap>
        <Typography variant="h4" sx={{ minWidth: 0, overflowWrap: 'anywhere' }}>
          {locQuery.data?.name ?? t('locations.detail.fallbackName')}
        </Typography>
        {locQuery.data && <Chip label={locQuery.data.typeName || locQuery.data.type} />}
        {locQuery.data?.siteName && (
          <Chip
            variant="outlined"
            label={
              canWrite
                ? locQuery.data.siteName
                : `${locQuery.data.siteName} · ${t('locations.sites.readOnly')}`
            }
          />
        )}
        {cards && locQuery.data?.type === 'Binder' && (
          <Link component={RouterLink} to={`/binder/${locationId}`}>
            {t('locations.detail.openBinderView')}
          </Link>
        )}
        <Box sx={{ flexGrow: 1 }} />
        {isPhone ? (
          <>
            {cards && canWrite && (
              <Button variant="contained" startIcon={<AddIcon />} onClick={() => setAddOpen(true)}>
                {t('locations.detail.addCard')}
              </Button>
            )}
            {secondaryActions.length > 0 && (
              <>
                <IconButton aria-label={t('locations.detail.moreActions')} onClick={(e) => setActionsAnchor(e.currentTarget)}>
                  <MoreVertIcon />
                </IconButton>
                <Menu anchorEl={actionsAnchor} open={!!actionsAnchor} onClose={() => setActionsAnchor(null)}>
                  {secondaryActions.map((a) => (
                    <MenuItem
                      key={a.key}
                      {...(a.to ? { component: RouterLink, to: a.to } : {})}
                      onClick={() => {
                        setActionsAnchor(null);
                        a.onClick?.();
                      }}
                    >
                      <ListItemIcon>{a.icon}</ListItemIcon>
                      <ListItemText>{a.label}</ListItemText>
                    </MenuItem>
                  ))}
                </Menu>
              </>
            )}
          </>
        ) : (
          <>
            {secondaryActions.map((a) =>
              a.to ? (
                <Button key={a.key} variant="outlined" startIcon={a.icon} component={RouterLink} to={a.to}>
                  {a.label}
                </Button>
              ) : (
                <Button key={a.key} variant="outlined" startIcon={a.icon} onClick={a.onClick}>
                  {a.label}
                </Button>
              ),
            )}
            {cards && canWrite && (
              <Button variant="contained" startIcon={<AddIcon />} onClick={() => setAddOpen(true)}>
                {t('locations.detail.addCard')}
              </Button>
            )}
          </>
        )}
      </Stack>
      {locQuery.data && (
        <Typography variant="body2" color="text.secondary">
          {cards &&
            t('locations.detail.summary', {
              count: locQuery.data.cardCount,
              countText: fmt.number(locQuery.data.cardCount),
              value: fmt.money(locQuery.data.totalMarketValue),
            })}
          {!!locQuery.data.bulkCards &&
            ' ' +
              t('locations.detail.bulkShare', {
                count: locQuery.data.bulkCards,
                countText: fmt.number(locQuery.data.bulkCards),
                value: fmt.money(locQuery.data.bulkValue ?? 0),
              })}
          {locQuery.data.productCount > 0 &&
            (cards ? ' · ' : '') +
              t(cards ? 'locations.products.summary' : 'locations.products.onlySummary', {
                count: locQuery.data.productCount,
                countText: fmt.number(locQuery.data.productCount),
                departments: departmentCounts(locQuery.data, t, fmt),
              })}
        </Typography>
      )}
      {isDeckBox && locQuery.data && <DeckBoxPanel loc={locQuery.data} onChanged={refresh} />}
      {locQuery.data && (
        <LocationCardFilterPanel
          loc={locQuery.data}
          onChanged={refresh}
          onShowOutside={(q) => {
            setSearch(q);
            sv.setState({ q });
          }}
          lane={selectedLane?.name ?? null}
          onLaneChange={setLane}
        />
      )}
      {locQuery.data && (!cards || locQuery.data.productCount > 0) && can('inventory.view') && (
        <LocationProductsPanel loc={locQuery.data} lane={selectedLane?.name ?? null} only={!cards} />
      )}
      {!cards && !can('inventory.view') && (
        <Typography variant="body2" color="text.secondary">
          {t('locations.products.noAccess')}
        </Typography>
      )}
      {cards && (
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
          <Box sx={{ flexGrow: 1, minWidth: { xs: '100%', sm: 0 } }}>
            <SearchBox
              value={search}
              onChange={setSearch}
              onSubmit={(q) => sv.setState({ q })}
              previewScope={{ containerId: locationId }}
            />
          </Box>
          <SavedViewPicker sv={sv} />
          <ToggleButtonGroup
            size="small"
            exclusive
            value={view}
            onChange={(_, v) => v && setViewMode(v)}
            aria-label={t('locations.detail.viewModeLabel')}
          >
            <ToggleButton value="table" aria-label={t('locations.detail.tableView')}>
              <ViewListIcon fontSize="small" />
            </ToggleButton>
            <ToggleButton value="stacks" aria-label={t('locations.detail.stackedView')}>
              <ViewColumnIcon fontSize="small" />
            </ToggleButton>
          </ToggleButtonGroup>
        </Stack>
      )}
      {!cards ? null : view === 'stacks' ? (
        <DeckStackView
          containerId={locationId}
          game={game}
          q={combineQueries(scopeQuery, sv.state.q)}
          groupMode={sv.state.groupBy ?? 'type'}
          onGroupModeChange={(groupBy) => sv.setState({ groupBy })}
        />
      ) : (
        <CardTable
          game={game}
          containerId={locationId}
          scopeQuery={scopeQuery}
          lanes={lanes}
          view={sv.state}
          onViewChange={sv.setState}
          extraSelectionActions={
            isDeckBox && canWrite && can('collection.edit')
              ? [
                  {
                    key: 'return',
                    icon: <CallSplitIcon />,
                    label: t('deckbox.return.returnSelected'),
                    onClick: (lotIds) => setReturning(lotIds),
                  },
                ]
              : undefined
          }
        />
      )}

      <AddCardDialog
        open={addOpen}
        target={{
          kind: 'location',
          locationId,
          // With a lane chosen, new cards go into it ("Red Box ▸ 2"); otherwise into their automatic lane.
          locationName: selectedLane
            ? t('dialogs.locationPicker.laneSuffix', {
                location: locQuery.data?.name ?? t('locations.detail.thisLocation'),
                lane: selectedLane.name,
              })
            : locQuery.data?.name ?? t('locations.detail.thisLocation'),
          lockGame: !!fixedGame,
          lane: selectedLane?.name ?? null,
        }}
        defaultGame={fixedGame ?? game}
        setFilter={fixedGame ? { game: fixedGame, sets: defaultSets.sets } : undefined}
        onClose={() => setAddOpen(false)}
      />
      <LocationImportDialog
        open={importOpen}
        locationId={locationId}
        locationName={locQuery.data?.name ?? t('locations.detail.thisLocation')}
        lanes={lanes}
        defaultLane={selectedLane?.name ?? null}
        onClose={() => setImportOpen(false)}
      />
      <PrintLabelsDialog
        open={labelsOpen}
        request={{ containerId: locationId, game, q: combineQueries(scopeQuery, sv.state.q) }}
        title={t('labels.printDialog.titleLocation', { name: locQuery.data?.name ?? t('locations.detail.thisLocation') })}
        onClose={() => setLabelsOpen(false)}
      />
      {returning && locQuery.data && (
        <DeckReturnDialog
          open
          loc={locQuery.data}
          lotIds={returning}
          onClose={() => {
            setReturning(null);
            refresh();
          }}
        />
      )}
      <AuditSummaryDialog
        open={auditSummary != null}
        result={auditSummary}
        // A lane audit returns here on its lane (`?lane=`), so the summary names it: "Red Box ▸ 2".
        locationName={
          selectedLane
            ? t('dialogs.locationPicker.laneSuffix', {
                location: locQuery.data?.name ?? t('locations.detail.thisLocation'),
                lane: selectedLane.name,
              })
            : locQuery.data?.name ?? t('locations.detail.thisLocation')
        }
        onClose={closeAuditSummary}
      />
    </Stack>
  );
}
