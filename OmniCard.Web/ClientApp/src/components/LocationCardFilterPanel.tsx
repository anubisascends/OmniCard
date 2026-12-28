import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link as RouterLink } from 'react-router-dom';
import { useMutation, useQuery } from '@tanstack/react-query';
import {
  Alert,
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,
  Link,
  ListItemIcon,
  ListItemText,
  Menu,
  MenuItem,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import CallSplitIcon from '@mui/icons-material/CallSplit';
import FactCheckIcon from '@mui/icons-material/FactCheck';
import PrintIcon from '@mui/icons-material/Print';
import FilterListIcon from '@mui/icons-material/FilterList';
import MoreVertIcon from '@mui/icons-material/MoreVert';
import ViewWeekIcon from '@mui/icons-material/ViewWeek';
import { api } from '../api/client';
import { showsCards } from '../lib/locationDepartments';
import type { LocationLaneDto, LocationSummaryDto } from '../api/types';
import { useFormatters } from '../i18n/format';
import { usePermissions } from '../context/usePermissions';
import { LocationCardFilterDialog } from './dialogs/LocationCardFilterDialog';
import { LocationLanesDialog } from './dialogs/LocationLanesDialog';
import { LaneLabelsDialog } from './dialogs/LaneLabelsDialog';
import { outsideLaneSetsQuery, outsideSetsQuery, useDefaultSets } from './locationCardFilter';

/** Location types that can be split into lanes (mirrors `StorageLane.Supports`). */
export const LANE_TYPES = ['Box', 'Display Case'];

/**
 * The location's game + default sets, under its title: what it's fixed to, an edit button, and a warning
 * when it holds cards outside its default sets (which are only a search default, so such cards are kept —
 * "Show them" searches for them). A deck box's game is shown by its deck-box panel, so only its sets are
 * listed here. Bulk holds every game and shows nothing.
 *
 * A box split into lanes shows its lanes instead: one chip per lane (with its card count) that narrows the
 * list to that lane, the chosen lane's game and sets, and the cards outside each lane's own sets.
 */
export function LocationCardFilterPanel({
  loc,
  onChanged,
  onShowOutside,
  lane,
  onLaneChange,
}: {
  loc: LocationSummaryDto;
  onChanged: () => void;
  /** Runs the given collection search on the page. */
  onShowOutside: (q: string) => void;
  /** The lane the page is narrowed to (its name), or null for all. */
  lane?: string | null;
  onLaneChange?: (lane: string | null) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { can } = usePermissions();
  const [editing, setEditing] = useState(false);
  const [editingLanes, setEditingLanes] = useState(false);
  const [laneMenu, setLaneMenu] = useState<HTMLElement | null>(null);
  const [splitting, setSplitting] = useState<LocationLaneDto | null>(null);
  // Lane labels: the lanes ticked when the dialog opens (null = closed).
  const [labelLanes, setLabelLanes] = useState<string[] | null>(null);
  // The location a lane was just moved out to (shown with a link).
  const [splitTo, setSplitTo] = useState<{ id: number; name: string } | null>(null);
  const isDeckBox = loc.type === 'Deck Box';
  const canEdit = loc.canWrite && can('locations.edit');
  const canHaveLanes = LANE_TYPES.includes(loc.type) && !loc.isSystem;
  const lanes = loc.lanes ?? [];
  const hasLanes = lanes.length >= 2;
  const selectedLane = hasLanes ? lanes.find((l) => l.name.toUpperCase() === (lane ?? '').toUpperCase()) ?? null : null;
  // The game and sets shown (and checked): the chosen lane's, else the location's own.
  const shownGame = selectedLane ? selectedLane.game : loc.game;
  const shownSets = selectedLane ? selectedLane.defaultSets : hasLanes ? [] : loc.defaultSets;
  const games = useQuery({ queryKey: ['games'], queryFn: () => api.games(), enabled: hasLanes || !!loc.game });
  const { sets } = useDefaultSets(shownGame, shownSets);
  const outsideQ = hasLanes
    ? outsideLaneSetsQuery(selectedLane ? [selectedLane] : lanes)
    : loc.game && loc.defaultSets.length > 0
      ? outsideSetsQuery(loc.defaultSets)
      : null;
  const outside = useQuery({
    queryKey: ['location-outside-sets', loc.id, outsideQ],
    queryFn: () => api.collection({ containerId: loc.id, game: hasLanes ? undefined : loc.game!, q: outsideQ!, take: 1 }),
    enabled: outsideQ != null && loc.cardCount > 0,
  });
  const outsideCount = outsideQ != null ? outside.data?.total ?? 0 : 0;

  if (loc.isSystem || (!loc.game && !canEdit && !hasLanes)) return null;
  const gameName = (id: string | null | undefined) =>
    id ? games.data?.find((g) => g.id === id)?.displayName ?? id : null;
  // The counts are of cards, so a location that doesn't take any shows the lanes' names alone.
  const cards = showsCards(loc);
  const laneLabel = (l: LocationLaneDto) => (cards ? `${l.name} · ${fmt.number(l.cardCount)}` : l.name);

  return (
    <Stack spacing={1}>
      {hasLanes && (
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
          <Typography variant="caption" color="text.secondary">
            {t('locations.lanes.chipsLabel')}
          </Typography>
          <Chip
            size="small"
            label={cards ? `${t('locations.lanes.all')} · ${fmt.number(loc.cardCount)}` : t('locations.lanes.all')}
            color={selectedLane ? 'default' : 'primary'}
            variant={selectedLane ? 'outlined' : 'filled'}
            onClick={() => onLaneChange?.(null)}
          />
          {lanes.map((l) => {
            const active = selectedLane?.id === l.id;
            const game = gameName(l.game);
            return (
              <Chip
                key={l.id}
                size="small"
                label={laneLabel(l)}
                title={game ? t('locations.lanes.chipTitle', { name: l.name, game }) : l.name}
                color={active ? 'primary' : 'default'}
                variant={active ? 'filled' : 'outlined'}
                onClick={() => onLaneChange?.(active ? null : l.name)}
              />
            );
          })}
          {canEdit && (
            <Button size="small" startIcon={<ViewWeekIcon />} onClick={() => setEditingLanes(true)}>
              {t('locations.lanes.edit')}
            </Button>
          )}
          {can('labels.print') && (
            <Button size="small" startIcon={<PrintIcon />} onClick={() => setLabelLanes(loc.lanes.map((l) => l.name))}>
              {t('locations.lanes.labels.button')}
            </Button>
          )}
          {selectedLane && (
            <>
              <IconButton
                size="small"
                aria-label={t('locations.lanes.actions', { name: selectedLane.name })}
                onClick={(e) => setLaneMenu(e.currentTarget)}
              >
                <MoreVertIcon fontSize="small" />
              </IconButton>
              <Menu anchorEl={laneMenu} open={!!laneMenu} onClose={() => setLaneMenu(null)}>
                {cards && loc.canWrite && can('collection.delete') && (
                  <MenuItem
                    component={RouterLink}
                    to={`/audit/${loc.id}?lane=${encodeURIComponent(selectedLane.name)}`}
                    onClick={() => setLaneMenu(null)}
                  >
                    <ListItemIcon>
                      <FactCheckIcon fontSize="small" />
                    </ListItemIcon>
                    <ListItemText>{t('locations.lanes.auditLane')}</ListItemText>
                  </MenuItem>
                )}
                {can('labels.print') && (
                  <MenuItem
                    onClick={() => {
                      setLaneMenu(null);
                      setLabelLanes([selectedLane.name]);
                    }}
                  >
                    <ListItemIcon>
                      <PrintIcon fontSize="small" />
                    </ListItemIcon>
                    <ListItemText>{t('locations.lanes.labels.one')}</ListItemText>
                  </MenuItem>
                )}
                {canEdit && can('locations.create') && (
                  <MenuItem
                    onClick={() => {
                      setLaneMenu(null);
                      setSplitting(selectedLane);
                    }}
                  >
                    <ListItemIcon>
                      <CallSplitIcon fontSize="small" />
                    </ListItemIcon>
                    <ListItemText>{t('locations.lanes.split_out.menu')}</ListItemText>
                  </MenuItem>
                )}
              </Menu>
            </>
          )}
        </Stack>
      )}
      {splitTo && (
        <Alert severity="success" onClose={() => setSplitTo(null)}>
          {t('locations.lanes.split_out.done')}{' '}
          <Link component={RouterLink} to={`/location/${splitTo.id}`}>
            {splitTo.name}
          </Link>
        </Alert>
      )}
      <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
        {!isDeckBox && (!hasLanes || selectedLane) && (
          <Chip
            size="small"
            variant="outlined"
            color={shownGame ? 'primary' : 'default'}
            label={
              shownGame
                ? t('locations.cardFilter.onlyGame', { game: gameName(shownGame) })
                : t('locations.cardFilter.anyGame')
            }
          />
        )}
        {sets.length > 0 && (
          <>
            <Typography variant="caption" color="text.secondary">
              {t('locations.cardFilter.defaultSetsLabel')}
            </Typography>
            {sets.map((s) => (
              <Chip key={s.setCode} size="small" label={s.setCode.toUpperCase()} title={s.setName} />
            ))}
          </>
        )}
        {canEdit && !hasLanes && (
          <Button size="small" startIcon={<FilterListIcon />} onClick={() => setEditing(true)}>
            {t('locations.cardFilter.edit')}
          </Button>
        )}
        {canEdit && !hasLanes && canHaveLanes && (
          <Button size="small" startIcon={<ViewWeekIcon />} onClick={() => setEditingLanes(true)}>
            {t('locations.lanes.split')}
          </Button>
        )}
      </Stack>
      {outsideCount > 0 && outsideQ && (
        <Alert
          severity="info"
          action={
            <Button color="inherit" size="small" onClick={() => onShowOutside(outsideQ)}>
              {t('locations.cardFilter.showOutside')}
            </Button>
          }
        >
          {hasLanes
            ? t('locations.lanes.outsideSets', { count: outsideCount, countText: fmt.number(outsideCount) })
            : t('locations.cardFilter.outsideSets', { count: outsideCount, countText: fmt.number(outsideCount) })}
        </Alert>
      )}
      {editing && (
        <LocationCardFilterDialog open loc={loc} onClose={() => setEditing(false)} onSaved={onChanged} />
      )}
      {editingLanes && (
        <LocationLanesDialog open loc={loc} onClose={() => setEditingLanes(false)} onSaved={onChanged} />
      )}
      {labelLanes && (
        <LaneLabelsDialog loc={loc} initialLanes={labelLanes} onClose={() => setLabelLanes(null)} />
      )}
      {splitting && (
        <SplitLaneDialog
          loc={loc}
          lane={splitting}
          onClose={() => setSplitting(null)}
          onDone={(created) => {
            setSplitting(null);
            setSplitTo({ id: created.id, name: created.name });
            onLaneChange?.(null);
            onChanged();
          }}
        />
      )}
    </Stack>
  );
}

/** Lane menu ▸ Move to its own location…: a new location in the same site takes the lane's cards, game and sets. */
function SplitLaneDialog({
  loc,
  lane,
  onClose,
  onDone,
}: {
  loc: LocationSummaryDto;
  lane: LocationLaneDto;
  onClose: () => void;
  onDone: (created: LocationSummaryDto) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [name, setName] = useState(`${loc.name} ${lane.name}`);
  const split = useMutation({
    mutationFn: () => api.locationSplitLane(loc.id, lane.id, name.trim()),
    onSuccess: onDone,
  });
  return (
    <Dialog open onClose={split.isPending ? undefined : onClose} maxWidth="xs" fullWidth>
      <DialogTitle>{t('locations.lanes.split_out.title', { name: lane.name })}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <Typography variant="body2" color="text.secondary">
            {t('locations.lanes.split_out.help', {
              count: lane.cardCount,
              countText: fmt.number(lane.cardCount),
            })}
            {loc.lanes.length === 2 && ` ${t('locations.lanes.split_out.collapseNote')}`}
          </Typography>
          <TextField
            autoFocus
            size="small"
            label={t('locations.lanes.split_out.name')}
            value={name}
            onChange={(e) => setName(e.target.value)}
            error={!name.trim()}
          />
          {split.isError && <Alert severity="error">{(split.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={split.isPending}>
          {t('common.actions.cancel')}
        </Button>
        <Button variant="contained" disabled={split.isPending || !name.trim()} onClick={() => split.mutate()}>
          {t('locations.lanes.split_out.confirm')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
