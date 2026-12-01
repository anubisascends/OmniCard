import { useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Button,
  Chip,
  CircularProgress,
  Dialog,
  DialogContent,
  DialogTitle,
  Divider,
  List,
  ListItemButton,
  ListSubheader,
  MenuItem,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import SearchIcon from '@mui/icons-material/Search';
import AddIcon from '@mui/icons-material/Add';
import ArrowBackIcon from '@mui/icons-material/ArrowBack';
import AutoModeIcon from '@mui/icons-material/AutoMode';
import { InputAdornment } from '@mui/material';
import { api } from '../../api/client';
import type { LocationLaneDto, LocationSummaryDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { groupLocations, headingFor } from '../../lib/locationGroups';
import { LOCATION_TYPES, isDeckBoxType } from '../../lib/locationTypes';
import { DeckBoxGamePicker } from '../DeckBoxGamePicker';
import { useSites } from '../../context/useSites';
import { ALL_SITES, SiteSelect } from '../SiteSelect';

import { SelectField } from '../SelectField';
/** Inline "create a new location" section, revealed from the picker so callers never have to leave. */
function CreateLocationSection({
  onCreated,
  types,
  defaultGame,
}: {
  onCreated: (id: number) => void;
  /** Restricts the type dropdown (the first entry is the default). */
  types?: string[];
  /** Pre-selected game for a new deck box. */
  defaultGame?: string;
}) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const { writable, defaultSite } = useSites();
  const [siteChoice, setSiteChoice] = useState<number | undefined>(undefined);
  const siteId = siteChoice ?? defaultSite?.id;
  const [open, setOpen] = useState(false);
  const [name, setName] = useState('');
  const typeOptions = types ? LOCATION_TYPES.filter((lt) => types.includes(lt.value)) : LOCATION_TYPES;
  const [type, setType] = useState<string>(typeOptions[0]?.value ?? 'Box');
  const [game, setGame] = useState(defaultGame ?? '');
  const [deckTypeId, setDeckTypeId] = useState<number | null>(null);
  const isDeckBox = isDeckBoxType(type);

  const trimmed = name.trim();
  const nameCheck = useQuery({
    // A name only has to be unique for its game (or no game) within its site. Only deck boxes get a game here.
    queryKey: ['loc-name-available', trimmed, isDeckBox ? game : '', siteId],
    queryFn: () => api.locationNameAvailable(trimmed, { game: isDeckBox ? game : null, siteId }),
    enabled: open && trimmed.length > 0,
  });
  const taken = trimmed.length > 0 && nameCheck.data?.available === false;
  const needsGame = isDeckBox && game.length === 0;

  const create = useMutation({
    mutationFn: () =>
      api.locationCreate({
        name: trimmed,
        type,
        game: isDeckBox ? game : null,
        deckTypeId: isDeckBox ? deckTypeId : null,
        siteId: siteId ?? null,
      }),
    onSuccess: (loc) => {
      qc.invalidateQueries({ queryKey: ['locations'] });
      qc.invalidateQueries({ queryKey: ['sites'] });
      setName('');
      setGame(defaultGame ?? '');
      setDeckTypeId(null);
      setOpen(false);
      onCreated(loc.id);
    },
  });

  return (
    <>
      <Divider sx={{ my: 1 }} />
      {open ? (
        <Stack spacing={1} sx={{ pt: 0.5 }}>
          <TextField
            size="small"
            autoFocus
            label={t('dialogs.locationPicker.newLocationName')}
            value={name}
            onChange={(e) => setName(e.target.value)}
            error={taken}
            helperText={taken ? t('dialogs.locationPicker.nameTaken') : ' '}
            onKeyDown={(e) => {
              if (e.key === 'Enter' && trimmed.length > 0 && !taken && !needsGame && !create.isPending)
                create.mutate();
            }}
          />
          {writable.length > 1 && (
            <SiteSelect
              sites={writable}
              value={siteId ?? writable[0].id}
              onChange={(v) => v !== ALL_SITES && setSiteChoice(v)}
              label={t('locations.sites.createIn')}
            />
          )}
          <SelectField size="small" label={t('common.labels.type')} value={type} onChange={(e) => setType(e.target.value)}>
            {typeOptions.map((t) => (
              <MenuItem key={t.value} value={t.value}>
                {t.label}
              </MenuItem>
            ))}
          </SelectField>
          {isDeckBox && (
            <DeckBoxGamePicker
              game={game}
              deckTypeId={deckTypeId}
              onGameChange={setGame}
              onDeckTypeChange={setDeckTypeId}
              direction="column"
            />
          )}
          {create.error && (
            <Typography variant="caption" color="error">
              {(create.error as Error).message}
            </Typography>
          )}
          <Stack direction="row" spacing={1} justifyContent="flex-end">
            <Button size="small" onClick={() => setOpen(false)}>
              {t('common.actions.cancel')}
            </Button>
            <Button
              size="small"
              variant="contained"
              startIcon={<AddIcon />}
              disabled={trimmed.length === 0 || taken || needsGame || create.isPending}
              onClick={() => create.mutate()}
            >
              {t('dialogs.locationPicker.createAndSelect')}
            </Button>
          </Stack>
        </Stack>
      ) : (
        <Button size="small" startIcon={<AddIcon />} onClick={() => setOpen(true)} sx={{ alignSelf: 'flex-start' }}>
          {t('dialogs.locationPicker.newLocation')}
        </Button>
      )}
    </>
  );
}

/**
 * Grouped, searchable location picker. Locations are grouped (Always Available first, then by type)
 * and sorted A→Z, with a search box to filter by name. Used anywhere a card (or cards) is moved to a
 * different location. When `allowCreate` (the default), a new location can be created inline and is
 * auto-selected — so callers (e.g. the scan page) never have to navigate away and lose their work.
 *
 * With `withLane`, picking a box split into lanes asks which lane next (or Automatic, the first lane that
 * takes the card); `onPick` then gets the lane's name, or null for Automatic / a location without lanes.
 */
export function LocationPickerDialog({
  open,
  title,
  excludeId,
  allowCreate = true,
  includeReadOnly = false,
  cardGames,
  types,
  withLane = false,
  onPick,
  onClose,
}: {
  open: boolean;
  title?: string;
  excludeId?: number;
  allowCreate?: boolean;
  /** Also offer locations in sites the user can only read (for values that aren't card targets,
   * e.g. where a sealed-inventory lot is stored). */
  includeReadOnly?: boolean;
  /** Games of the card(s) being moved. When set, deck-box targets locked to a different game are
   * disabled (the server hard-blocks the move anyway — this is the matching UX guard). */
  cardGames?: string[];
  /** Only offer locations of these types (e.g. `['DeckBox']`); inline create is limited to them too. */
  types?: string[];
  /** Ask for the lane when the picked location has lanes. */
  withLane?: boolean;
  onPick: (id: number, lane?: string | null) => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { multiSite } = useSites();
  // A location fixed to a game (a deck box, or a binder/box given one) that the moving cards don't share
  // can't receive them.
  const gameBlocked = (locGame?: string | null) =>
    !!locGame && cardGames != null && cardGames.length > 0 && !cardGames.includes(locGame);
  // A lane fixed to a game takes only that game's cards; a box split into lanes needs a lane for each game.
  const laneBlocked = (lane: LocationLaneDto) =>
    !!lane.game && cardGames != null && cardGames.some((g) => g !== lane.game);
  const locationBlocked = (l: LocationSummaryDto) =>
    gameBlocked(l.game) ||
    (l.lanes?.length >= 2 &&
      cardGames != null &&
      cardGames.some((g) => !l.lanes.some((lane) => !lane.game || lane.game === g)));
  // The location whose lane is being chosen (the second step), if any.
  const [laneStep, setLaneStep] = useState<LocationSummaryDto | null>(null);
  useEffect(() => {
    if (!open) setLaneStep(null);
  }, [open]);
  const pick = (l: LocationSummaryDto) => {
    if (withLane && l.lanes?.length >= 2) setLaneStep(l);
    else onPick(l.id, null);
  };
  const { data, isLoading } = useQuery({ queryKey: ['locations', undefined], queryFn: () => api.locations(), enabled: open });
  const games = useQuery({ queryKey: ['games'], queryFn: () => api.games(), enabled: open });
  const gameName = (id?: string | null) => games.data?.find((g) => g.id === id)?.displayName ?? id;
  const [search, setSearch] = useState('');

  const groups = useMemo(() => {
    const term = search.trim().toLowerCase();
    const filtered = (data ?? [])
      .filter((l) => l.id !== excludeId)
      // Only locations the user may change can receive cards (read-only sites are excluded unless asked).
      .filter((l) => includeReadOnly || l.canWrite !== false)
      .filter((l) => !types || types.includes(l.type))
      .filter((l) => (term ? l.name.toLowerCase().includes(term) : true));
    return groupLocations(filtered);
  }, [data, search, excludeId, types, includeReadOnly]);

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle sx={{ pb: 1 }}>{title ?? t('dialogs.locationPicker.defaultTitle')}</DialogTitle>
      <DialogContent>
        {laneStep ? (
          <LaneStep
            loc={laneStep}
            isBlocked={laneBlocked}
            gameName={gameName}
            onBack={() => setLaneStep(null)}
            onPick={(lane) => onPick(laneStep.id, lane)}
          />
        ) : (
        <>
        <TextField
          fullWidth
          size="small"
          autoFocus
          placeholder={t('dialogs.locationPicker.searchPlaceholder')}
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          slotProps={{
            input: {
              startAdornment: (
                <InputAdornment position="start">
                  <SearchIcon fontSize="small" />
                </InputAdornment>
              ),
            },
          }}
          sx={{ mb: 1 }}
        />
        {isLoading ? (
          <Stack alignItems="center" sx={{ py: 3 }}>
            <CircularProgress size={24} />
          </Stack>
        ) : groups.length === 0 ? (
          <Typography variant="body2" color="text.secondary" sx={{ py: 2 }}>
            {t('dialogs.locationPicker.noMatches')}
          </Typography>
        ) : (
          <List dense disablePadding sx={{ maxHeight: '55vh', overflowY: 'auto' }}>
            {groups.map((g) => (
              <li key={g.key}>
                <ul style={{ padding: 0 }}>
                  <ListSubheader disableSticky sx={{ bgcolor: 'transparent', lineHeight: '28px' }}>
                    {headingFor(g.key, g.heading)}
                  </ListSubheader>
                  {g.items.map((l) => {
                    const blocked = locationBlocked(l);
                    return (
                      <ListItemButton
                        key={l.id}
                        disabled={blocked}
                        onClick={() => pick(l)}
                        sx={{ borderRadius: 1 }}
                        title={blocked ? t('dialogs.locationPicker.gameBlocked', { game: gameName(l.game) }) : undefined}
                      >
                        <Stack direction="row" spacing={1} alignItems="center" sx={{ width: '100%' }}>
                          <Stack sx={{ flexGrow: 1, minWidth: 0 }}>
                            <Typography variant="body2" noWrap>
                              {l.name}
                            </Typography>
                            {multiSite && l.siteName && (
                              <Typography variant="caption" color="text.secondary" noWrap>
                                {l.siteName}
                              </Typography>
                            )}
                          </Stack>
                          <Typography variant="caption" color="text.secondary">
                            {fmt.number(l.cardCount)}
                          </Typography>
                          {l.lanes?.length >= 2 && (
                            <Chip
                              size="small"
                              variant="outlined"
                              label={t('locations.lanes.count', { count: l.lanes.length, countText: fmt.number(l.lanes.length) })}
                            />
                          )}
                          <Chip size="small" variant="outlined" label={l.type} />
                        </Stack>
                      </ListItemButton>
                    );
                  })}
                </ul>
              </li>
            ))}
          </List>
        )}
        {allowCreate && !isLoading && (
          <CreateLocationSection
            onCreated={(id) => onPick(id, null)}
            types={types}
            defaultGame={cardGames?.length === 1 ? cardGames[0] : undefined}
          />
        )}
        </>
        )}
      </DialogContent>
    </Dialog>
  );
}

/** Second step of the picker for a box split into lanes: Automatic, or one of its lanes. */
function LaneStep({
  loc,
  isBlocked,
  gameName,
  onBack,
  onPick,
}: {
  loc: LocationSummaryDto;
  isBlocked: (lane: LocationLaneDto) => boolean;
  gameName: (id?: string | null) => string | null | undefined;
  onBack: () => void;
  onPick: (lane: string | null) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  return (
    <Stack spacing={1}>
      <Stack direction="row" spacing={1} alignItems="center">
        <Button size="small" startIcon={<ArrowBackIcon />} onClick={onBack}>
          {t('common.actions.back')}
        </Button>
        <Typography variant="subtitle2" noWrap sx={{ minWidth: 0 }}>
          {t('dialogs.locationPicker.whichLane', { name: loc.name })}
        </Typography>
      </Stack>
      <List dense disablePadding sx={{ maxHeight: '55vh', overflowY: 'auto' }}>
        <ListItemButton autoFocus onClick={() => onPick(null)} sx={{ borderRadius: 1 }}>
          <Stack direction="row" spacing={1} alignItems="center" sx={{ width: '100%' }}>
            <AutoModeIcon fontSize="small" color="action" />
            <Stack sx={{ flexGrow: 1, minWidth: 0 }}>
              <Typography variant="body2">{t('dialogs.locationPicker.autoLane')}</Typography>
              <Typography variant="caption" color="text.secondary">
                {t('dialogs.locationPicker.autoLaneHelp')}
              </Typography>
            </Stack>
          </Stack>
        </ListItemButton>
        {loc.lanes.map((lane) => {
          const blocked = isBlocked(lane);
          return (
            <ListItemButton
              key={lane.id}
              disabled={blocked}
              onClick={() => onPick(lane.name)}
              sx={{ borderRadius: 1 }}
              title={blocked ? t('dialogs.locationPicker.gameBlocked', { game: gameName(lane.game) }) : undefined}
            >
              <Stack direction="row" spacing={1} alignItems="center" sx={{ width: '100%' }}>
                <Stack sx={{ flexGrow: 1, minWidth: 0 }}>
                  <Typography variant="body2" noWrap>
                    {lane.name}
                  </Typography>
                  {lane.game && (
                    <Typography variant="caption" color="text.secondary" noWrap>
                      {gameName(lane.game)}
                    </Typography>
                  )}
                </Stack>
                <Typography variant="caption" color="text.secondary">
                  {fmt.number(lane.cardCount)}
                </Typography>
              </Stack>
            </ListItemButton>
          );
        })}
      </List>
    </Stack>
  );
}
