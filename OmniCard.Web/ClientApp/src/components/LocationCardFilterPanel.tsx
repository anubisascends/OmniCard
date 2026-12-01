import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Chip, Stack, Typography } from '@mui/material';
import FilterListIcon from '@mui/icons-material/FilterList';
import ViewWeekIcon from '@mui/icons-material/ViewWeek';
import { api } from '../api/client';
import type { LocationLaneDto, LocationSummaryDto } from '../api/types';
import { useFormatters } from '../i18n/format';
import { usePermissions } from '../context/usePermissions';
import { LocationCardFilterDialog } from './dialogs/LocationCardFilterDialog';
import { LocationLanesDialog } from './dialogs/LocationLanesDialog';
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
  const laneLabel = (l: LocationLaneDto) => `${l.name} · ${fmt.number(l.cardCount)}`;

  return (
    <Stack spacing={1}>
      {hasLanes && (
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
          <Typography variant="caption" color="text.secondary">
            {t('locations.lanes.chipsLabel')}
          </Typography>
          <Chip
            size="small"
            label={`${t('locations.lanes.all')} · ${fmt.number(loc.cardCount)}`}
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
        </Stack>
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
    </Stack>
  );
}
