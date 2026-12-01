import { useEffect, useMemo, useRef, useState } from 'react';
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
import { groupLocations, headingFor, type LocationGroup } from '../../lib/locationGroups';
import { useUserPreference } from '../../lib/userPreferences';
import { LOCATION_TYPES, isDeckBoxType } from '../../lib/locationTypes';
import { DeckBoxGamePicker } from '../DeckBoxGamePicker';
import { useSites } from '../../context/useSites';
import { ALL_SITES, SiteSelect } from '../SiteSelect';

import { SelectField } from '../SelectField';

/** How many recently picked locations the picker remembers and shows first. */
const RECENT_MAX = 6;
const RECENT_KEY = '__recent__';
/** Rows moved by Page Up / Page Down. */
const PAGE_STEP = 8;
/** Height of a group heading; rows keep this clear when scrolled into view under a sticky heading. */
const HEADING_HEIGHT = 28;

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
  const { data, isLoading } = useQuery({ queryKey: ['locations', undefined], queryFn: () => api.locations(), enabled: open });
  const games = useQuery({ queryKey: ['games'], queryFn: () => api.games(), enabled: open });
  const gameName = (id?: string | null) => games.data?.find((g) => g.id === id)?.displayName ?? id;
  const [search, setSearch] = useState('');
  // Locations the moving cards can't go into are hidden unless asked for.
  const [showBlocked, setShowBlocked] = useState(false);
  // Each opening starts fresh: an old search would hide the Recent group.
  useEffect(() => {
    if (open) {
      setSearch('');
      setShowBlocked(false);
    }
  }, [open]);
  // Keyboard highlight: an index into `rows` (the pickable rows, top to bottom).
  const [active, setActive] = useState(0);
  const listRef = useRef<HTMLUListElement>(null);

  // The locations picked most recently (newest first), remembered per user.
  const [prefs, setPrefs] = useUserPreference<{ recent: number[] }>('locationPicker', { recent: [] });
  const recentIds = useMemo(
    () => (Array.isArray(prefs.recent) ? prefs.recent.filter((n) => Number.isInteger(n)).slice(0, RECENT_MAX) : []),
    [prefs.recent],
  );
  const choose = (id: number, lane: string | null) => {
    setPrefs({ recent: [id, ...recentIds.filter((x) => x !== id)].slice(0, RECENT_MAX) });
    onPick(id, lane);
  };
  const pick = (l: LocationSummaryDto) => {
    if (withLane && l.lanes?.length >= 2) setLaneStep(l);
    else choose(l.id, null);
  };

  const { groups, blockedCount } = useMemo(() => {
    const term = search.trim().toLowerCase();
    const matching = (data ?? [])
      .filter((l) => l.id !== excludeId)
      // Only locations the user may change can receive cards (read-only sites are excluded unless asked).
      .filter((l) => includeReadOnly || l.canWrite !== false)
      .filter((l) => !types || types.includes(l.type))
      .filter((l) => (term ? l.name.toLowerCase().includes(term) : true));
    const blocked = matching.filter(locationBlocked).length;
    const shown = showBlocked ? matching : matching.filter((l) => !locationBlocked(l));
    const grouped: LocationGroup[] = groupLocations(shown);
    if (!term) {
      const byId = new Map(shown.map((l) => [l.id, l]));
      const recent = recentIds.map((id) => byId.get(id)).filter((l): l is LocationSummaryDto => !!l);
      if (recent.length > 0) grouped.unshift({ key: RECENT_KEY, heading: '', items: recent });
    }
    return { groups: grouped, blockedCount: blocked };
    // locationBlocked only reads cardGames.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [data, search, excludeId, types, includeReadOnly, showBlocked, recentIds, cardGames]);

  // Pickable rows in display order, and each row's index (keyed by group + location, as Recent repeats some).
  const { rows, rowIndex } = useMemo(() => {
    const list: LocationSummaryDto[] = [];
    const index = new Map<string, number>();
    for (const g of groups)
      for (const l of g.items)
        if (!locationBlocked(l)) {
          index.set(`${g.key}:${l.id}`, list.length);
          list.push(l);
        }
    return { rows: list, rowIndex: index };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [groups]);

  // Keyboard moves (and a fresh list) bring the highlight into view; a mouse hover never scrolls the list.
  const scrollToActive = useRef(false);
  useEffect(() => {
    scrollToActive.current = true;
    setActive(0);
  }, [search, showBlocked, open]);
  useEffect(() => {
    if (active >= rows.length && rows.length > 0) setActive(rows.length - 1);
  }, [active, rows.length]);
  useEffect(() => {
    if (!scrollToActive.current) return;
    const el = listRef.current?.querySelector(`[data-row="${active}"]`);
    if (!el) return;
    scrollToActive.current = false;
    if (active === 0) listRef.current!.scrollTop = 0; // Show the first group's heading too.
    else el.scrollIntoView({ block: 'nearest' });
  }, [active, groups]);

  const onSearchKey = (e: React.KeyboardEvent) => {
    const last = rows.length - 1;
    const move = (to: number) => {
      e.preventDefault();
      scrollToActive.current = true;
      setActive(Math.max(0, Math.min(last, to)));
    };
    if (e.key === 'ArrowDown') move(active + 1);
    else if (e.key === 'ArrowUp') move(active - 1);
    else if (e.key === 'PageDown') move(active + PAGE_STEP);
    else if (e.key === 'PageUp') move(active - PAGE_STEP);
    else if (e.key === 'Enter' && rows[active]) {
      e.preventDefault();
      pick(rows[active]);
    }
  };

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
            onPick={(lane) => choose(laneStep.id, lane)}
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
          onKeyDown={onSearchKey}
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
          <List ref={listRef} dense disablePadding sx={{ maxHeight: '55vh', overflowY: 'auto' }}>
            {groups.map((g) => (
              <li key={g.key}>
                <ul style={{ padding: 0 }}>
                  {/* Sticky, so the group in view is always named; the overlay matches the dialog's paper in dark mode. */}
                  <ListSubheader
                    sx={{
                      bgcolor: 'background.paper',
                      backgroundImage: 'var(--Paper-overlay)',
                      lineHeight: `${HEADING_HEIGHT}px`,
                      zIndex: 1,
                    }}
                  >
                    {g.key === RECENT_KEY ? t('dialogs.locationPicker.recent') : headingFor(g.key, g.heading)}
                  </ListSubheader>
                  {g.items.map((l) => {
                    const blocked = locationBlocked(l);
                    const row = rowIndex.get(`${g.key}:${l.id}`);
                    return (
                      <ListItemButton
                        key={l.id}
                        data-row={row}
                        disabled={blocked}
                        selected={row === active}
                        onClick={() => pick(l)}
                        onMouseMove={() => row != null && row !== active && setActive(row)}
                        sx={{ borderRadius: 1, scrollMarginTop: HEADING_HEIGHT }}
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
        {!isLoading && (showBlocked || blockedCount > 0) && (
          <Button size="small" color="inherit" onClick={() => setShowBlocked((v) => !v)} sx={{ mt: 0.5, color: 'text.secondary' }}>
            {showBlocked
              ? t('dialogs.locationPicker.hideUnavailable')
              : t('dialogs.locationPicker.showUnavailable', { count: blockedCount, countText: fmt.number(blockedCount) })}
          </Button>
        )}
        {allowCreate && !isLoading && (
          <CreateLocationSection
            onCreated={(id) => choose(id, null)}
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
