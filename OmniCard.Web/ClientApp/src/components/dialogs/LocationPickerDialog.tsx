import { useEffect, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Badge,
  Button,
  ButtonBase,
  Chip,
  CircularProgress,
  Collapse,
  Dialog,
  DialogContent,
  DialogTitle,
  Divider,
  IconButton,
  InputAdornment,
  List,
  ListItemButton,
  ListSubheader,
  MenuItem,
  Stack,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Tooltip,
  Typography,
} from '@mui/material';
import SearchIcon from '@mui/icons-material/Search';
import AddIcon from '@mui/icons-material/Add';
import ArrowBackIcon from '@mui/icons-material/ArrowBack';
import AutoModeIcon from '@mui/icons-material/AutoMode';
import ExpandMoreIcon from '@mui/icons-material/ExpandMore';
import FilterListIcon from '@mui/icons-material/FilterList';
import StarIcon from '@mui/icons-material/Star';
import StarBorderIcon from '@mui/icons-material/StarBorder';
import { api } from '../../api/client';
import type { LocationLaneDto, LocationSummaryDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { byName, groupLocations, headingFor, typeKeyOf, typeNameOf } from '../../lib/locationGroups';
import { SINGLES, refusedDepartments } from '../../lib/locationDepartments';
import { useLocationTypes } from '../../lib/useLocationTypes';
import { locationMatchScore } from '../../lib/locationSearch';
import { useUserPreference } from '../../lib/userPreferences';
import { useCanHover } from '../../lib/responsive';
import { isDeckBoxType } from '../../lib/locationTypes';
import { DeckBoxGamePicker } from '../DeckBoxGamePicker';
import { useSites } from '../../context/useSites';
import { ALL_SITES, SiteSelect } from '../SiteSelect';

import { SelectField } from '../SelectField';

/** How many recently picked locations the picker remembers and shows first. */
const RECENT_MAX = 6;
const RECENT_KEY = '__recent__';
const FAVORITES_KEY = '__favorites__';
const MATCHES_KEY = '__matches__';
/** Game filter value for locations that take any game. */
const NO_GAME = '';
/** Rows moved by Page Up / Page Down. */
const PAGE_STEP = 8;
/** Height of a group heading; rows keep this clear when scrolled into view under a sticky heading. */
const HEADING_HEIGHT = 30;

type GroupBy = 'type' | 'site';

/** What the picker remembers per user (key `locationPicker`). */
interface PickerPrefs {
  /** Most recently picked location ids, newest first. */
  recent: number[];
  /** Starred location ids. */
  favorites: number[];
  /** Keys of the groups the user collapsed. */
  collapsed: string[];
  groupBy: GroupBy;
  /** Whether the filter panel is open. */
  showFilters: boolean;
}
const PREF_DEFAULTS: PickerPrefs = { recent: [], favorites: [], collapsed: [], groupBy: 'type', showFilters: false };

const intList = (v: unknown, max = 500) =>
  Array.isArray(v) ? v.filter((n): n is number => Number.isInteger(n)).slice(0, max) : [];
const stringList = (v: unknown, max = 200) =>
  Array.isArray(v) ? v.filter((s): s is string => typeof s === 'string').slice(0, max) : [];

/** A section of the list. `showType`/`showSite` say whether rows repeat those details (a group by type doesn't). */
interface PickerGroup {
  key: string;
  heading: string;
  items: LocationSummaryDto[];
  collapsible: boolean;
  showType: boolean;
  showSite: boolean;
}

/** A row of toggle chips for one filter (OR within the row; rows combine with AND). */
function FilterChips<T extends string | number>({
  label,
  options,
  selected,
  onChange,
}: {
  label: string;
  options: { value: T; label: string }[];
  selected: T[];
  onChange: (next: T[]) => void;
}) {
  return (
    <Stack direction="row" spacing={1} alignItems="baseline">
      <Typography variant="caption" color="text.secondary" sx={{ width: 56, flexShrink: 0 }}>
        {label}
      </Typography>
      <Stack direction="row" useFlexGap flexWrap="wrap" gap={0.5}>
        {options.map((o) => {
          const on = selected.includes(o.value);
          return (
            <Chip
              key={String(o.value)}
              size="small"
              label={o.label}
              color={on ? 'primary' : 'default'}
              variant={on ? 'filled' : 'outlined'}
              aria-pressed={on}
              onClick={() => onChange(on ? selected.filter((v) => v !== o.value) : [...selected, o.value])}
            />
          );
        })}
      </Stack>
    </Stack>
  );
}

/** Inline "create a new location" section, revealed from the picker so callers never have to leave. */
function CreateLocationSection({
  onCreated,
  types,
  departments,
  defaultGame,
}: {
  onCreated: (id: number) => void;
  /** Restricts the type dropdown (the first entry is the default). */
  types?: string[];
  /** What's being moved: types that don't take it are greyed out. */
  departments?: string[];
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
  const { offered } = useLocationTypes(types, open);
  const [typeId, setTypeId] = useState<number | null>(null);
  const takes = (lt: (typeof offered)[number]) => refusedDepartments(lt, departments).length === 0;
  const chosen = offered.find((lt) => lt.id === typeId) ?? offered.find(takes);
  const type = chosen?.kind ?? 'Box';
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
        typeId: chosen?.id,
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
              if (e.key === 'Enter' && chosen && trimmed.length > 0 && !taken && !needsGame && !create.isPending)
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
          <SelectField size="small" label={t('common.labels.type')} value={chosen?.id ?? ''} onChange={(e) => setTypeId(Number(e.target.value))}>
            {offered.map((lt) => (
              <MenuItem key={lt.id} value={lt.id} disabled={!takes(lt)}>
                {lt.name}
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
              disabled={!chosen || trimmed.length === 0 || taken || needsGame || create.isPending}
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
 * Grouped, searchable location picker. Shows the user's recent and starred locations first, then every
 * location grouped by type (or by site), A→Z; groups collapse, and filter chips narrow by type, game and
 * site. The search matches every typed word against the name, site, game, type and lane names, best name
 * matches first; arrow keys + Enter pick from the search box. Locations that can't take `cardGames` are
 * hidden unless asked for; ones whose type doesn't take `departments` stay in the list, greyed out with the reason.
 * When `allowCreate` (the default), a new location can be created inline and is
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
  departments,
  types,
  siteIds,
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
  /** Games of the card(s) being moved. When set, locations fixed to a different game are hidden (or shown
   * disabled on request) — the server hard-blocks the move anyway; this is the matching UX guard. */
  cardGames?: string[];
  /** Departments (LocationDepartment names) of what's being placed; locations whose type refuses one are greyed out.
   * Left out with `cardGames` = single cards. */
  departments?: string[];
  /** Only offer locations of these types (enum names, e.g. `['DeckBox']`); inline create is limited to them too. */
  types?: string[];
  /** Only offer locations in these sites (e.g. a site's own Buy List set-aside location). */
  siteIds?: number[];
  /** Ask for the lane when the picked location has lanes. */
  withLane?: boolean;
  onPick: (id: number, lane?: string | null) => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { multiSite } = useSites();
  const canHover = useCanHover();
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
  const moving = departments ?? (cardGames ? SINGLES : undefined);
  const refused = (l: LocationSummaryDto) => refusedDepartments(l, moving);
  const unavailable = (l: LocationSummaryDto) => locationBlocked(l) || refused(l).length > 0;
  const whyNot = (l: LocationSummaryDto) => {
    const departmentsRefused = refused(l);
    return departmentsRefused.length > 0
      ? t('dialogs.locationPicker.departmentBlocked', {
          type: typeNameOf(l),
          departments: departmentsRefused.map((d) => t(`locations.departments.${d}`)).join(', '),
        })
      : t('dialogs.locationPicker.gameBlocked', { game: gameName(l.game) });
  };
  // The location whose lane is being chosen (the second step), if any.
  const [laneStep, setLaneStep] = useState<LocationSummaryDto | null>(null);
  useEffect(() => {
    if (!open) setLaneStep(null);
  }, [open]);
  const { data, isLoading } = useQuery({ queryKey: ['locations', undefined], queryFn: () => api.locations(), enabled: open });
  const games = useQuery({ queryKey: ['games'], queryFn: () => api.games(), enabled: open });
  const gameName = (id?: string | null) => games.data?.find((g) => g.id === id)?.displayName ?? id;
  // The API sends the display type ("Deck Box"); `types` and the translations use the enum name ("DeckBox").
  const typeValue = (type: string) => type.replace(/\s+/g, '');
  const typeLabel = (l: LocationSummaryDto) =>
    typeKeyOf(l) === l.type ? t(`locations.types.${typeValue(l.type)}`, { defaultValue: l.type }) : typeNameOf(l);

  const [search, setSearch] = useState('');
  // Locations the moving cards can't go into are hidden unless asked for.
  const [showBlocked, setShowBlocked] = useState(false);
  const [typeFilter, setTypeFilter] = useState<string[]>([]);
  const [gameFilter, setGameFilter] = useState<string[]>([]);
  const [siteFilter, setSiteFilter] = useState<number[]>([]);
  // Each opening starts fresh: an old search or filter would hide what the user expects to see.
  useEffect(() => {
    if (open) {
      setSearch('');
      setShowBlocked(false);
      setTypeFilter([]);
      setGameFilter([]);
      setSiteFilter([]);
    }
  }, [open]);
  // Keyboard highlight: an index into `rows` (the pickable rows, top to bottom).
  const [activeIndex, setActive] = useState(0);
  const listRef = useRef<HTMLUListElement>(null);

  const [rawPrefs, setPrefs] = useUserPreference<PickerPrefs>('locationPicker', PREF_DEFAULTS);
  const prefs = useMemo<PickerPrefs>(
    () => ({
      recent: intList(rawPrefs.recent, RECENT_MAX),
      favorites: intList(rawPrefs.favorites),
      collapsed: stringList(rawPrefs.collapsed),
      groupBy: rawPrefs.groupBy === 'site' ? 'site' : 'type',
      showFilters: rawPrefs.showFilters === true,
    }),
    [rawPrefs],
  );
  const groupBy: GroupBy = multiSite ? prefs.groupBy : 'type';
  const favoriteSet = useMemo(() => new Set(prefs.favorites), [prefs.favorites]);
  const collapsedSet = useMemo(() => new Set(prefs.collapsed), [prefs.collapsed]);
  const toggleFavorite = (id: number) =>
    setPrefs({ favorites: favoriteSet.has(id) ? prefs.favorites.filter((x) => x !== id) : [...prefs.favorites, id] });
  const toggleCollapsed = (key: string) =>
    setPrefs({ collapsed: collapsedSet.has(key) ? prefs.collapsed.filter((k) => k !== key) : [...prefs.collapsed, key] });

  const choose = (id: number, lane: string | null) => {
    setPrefs({ recent: [id, ...prefs.recent.filter((x) => x !== id)].slice(0, RECENT_MAX) });
    onPick(id, lane);
  };
  const pick = (l: LocationSummaryDto) => {
    if (withLane && l.lanes?.length >= 2) setLaneStep(l);
    else choose(l.id, null);
  };

  // Every location this picker may offer, before the user's own filters and search.
  const candidates = useMemo(
    () =>
      (data ?? [])
        .filter((l) => l.id !== excludeId)
        // Only locations the user may change can receive cards (read-only sites are excluded unless asked).
        .filter((l) => includeReadOnly || l.canWrite !== false)
        .filter((l) => !types || types.includes(typeValue(l.type)))
        .filter((l) => !siteIds || siteIds.includes(l.siteId)),
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [data, excludeId, types, includeReadOnly, siteIds?.join(',')],
  );

  // Filter choices: only values that occur among the candidates.
  const typeOptions = [...new Map(candidates.map((l) => [typeKeyOf(l), typeNameOf(l)])).entries()]
    .map(([value, name]) => ({ value, label: headingFor(value, name) }))
    .sort((a, b) => a.label.localeCompare(b.label));
  const gameOptions = [...new Set(candidates.map((l) => l.game ?? NO_GAME))]
    .map((v) => ({ value: v, label: v === NO_GAME ? t('dialogs.locationPicker.anyGame') : (gameName(v) ?? v) }))
    .sort((a, b) => (a.value === NO_GAME ? 1 : b.value === NO_GAME ? -1 : a.label.localeCompare(b.label)));
  const siteOptions = [...new Map(candidates.map((l) => [l.siteId, l.siteName ?? String(l.siteId)])).entries()]
    .map(([value, label]) => ({ value, label }))
    .sort((a, b) => a.label.localeCompare(b.label));
  const filterCount = typeFilter.length + gameFilter.length + siteFilter.length;
  const clearFilters = () => {
    setTypeFilter([]);
    setGameFilter([]);
    setSiteFilter([]);
  };

  const { groups, blockedCount } = useMemo(() => {
    const filtered = candidates
      .filter((l) => typeFilter.length === 0 || typeFilter.includes(typeKeyOf(l)))
      .filter((l) => gameFilter.length === 0 || gameFilter.includes(l.game ?? NO_GAME))
      .filter((l) => siteFilter.length === 0 || siteFilter.includes(l.siteId));
    const term = search.trim();
    const details = (l: LocationSummaryDto) =>
      [l.siteName, gameName(l.game), l.type, typeLabel(l), ...(l.lanes ?? []).map((lane) => lane.name)]
        .filter(Boolean)
        .join(' ');
    const scores = new Map<number, number>();
    const matching = term
      ? filtered.filter((l) => {
          const s = locationMatchScore(l.name, details(l), term);
          if (s != null) scores.set(l.id, s);
          return s != null;
        })
      : filtered;
    const blocked = matching.filter(locationBlocked).length;
    const shown = showBlocked ? matching : matching.filter((l) => !locationBlocked(l));
    const list: PickerGroup[] = [];

    if (term) {
      // One ranked list: best name match first, then starred, then recently used, then A→Z.
      const recentRank = (id: number) => {
        const i = prefs.recent.indexOf(id);
        return i < 0 ? RECENT_MAX : i;
      };
      const ranked = [...shown].sort(
        (a, b) =>
          scores.get(a.id)! - scores.get(b.id)! ||
          Number(favoriteSet.has(b.id)) - Number(favoriteSet.has(a.id)) ||
          recentRank(a.id) - recentRank(b.id) ||
          byName(a, b),
      );
      if (ranked.length > 0)
        list.push({
          key: MATCHES_KEY,
          heading: t('dialogs.locationPicker.matches'),
          items: ranked,
          collapsible: false,
          showType: true,
          showSite: true,
        });
      return { groups: list, blockedCount: blocked };
    }

    const byId = new Map(shown.map((l) => [l.id, l]));
    const recent = prefs.recent.map((id) => byId.get(id)).filter((l): l is LocationSummaryDto => !!l);
    if (recent.length > 0)
      list.push({ key: RECENT_KEY, heading: t('dialogs.locationPicker.recent'), items: recent, collapsible: true, showType: true, showSite: true });
    const favorites = shown.filter((l) => favoriteSet.has(l.id)).sort(byName);
    if (favorites.length > 0)
      list.push({ key: FAVORITES_KEY, heading: t('dialogs.locationPicker.favorites'), items: favorites, collapsible: true, showType: true, showSite: true });

    if (groupBy === 'site') {
      const bySite = new Map<number, LocationSummaryDto[]>();
      for (const l of shown) (bySite.get(l.siteId) ?? bySite.set(l.siteId, []).get(l.siteId)!).push(l);
      const siteGroups = [...bySite.entries()].map(([siteId, items]) => ({
        key: `site:${siteId}`,
        heading: items[0].siteName ?? String(siteId),
        // Within a site: by type, then A→Z.
        items: items.sort((a, b) => headingFor(typeKeyOf(a), typeNameOf(a)).localeCompare(headingFor(typeKeyOf(b), typeNameOf(b))) || byName(a, b)),
        collapsible: true,
        showType: true,
        showSite: false,
      }));
      list.push(...siteGroups.sort((a, b) => a.heading.localeCompare(b.heading)));
    } else {
      for (const g of groupLocations(shown))
        list.push({
          key: g.key,
          heading: headingFor(g.key, g.heading),
          items: g.items,
          collapsible: true,
          // Always Available mixes types; the type groups don't need to repeat it.
          showType: g.key === '__always__',
          showSite: true,
        });
    }
    return { groups: list, blockedCount: blocked };
    // locationBlocked/gameName/typeLabel only read cardGames, games and t.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [candidates, search, typeFilter, gameFilter, siteFilter, showBlocked, prefs, favoriteSet, groupBy, cardGames, games.data, t]);

  // Pickable rows in display order (collapsed groups and blocked rows skipped), and each row's index
  // (keyed by group + location, as Recent and Favorites repeat locations).
  const { rows, rowIndex } = useMemo(() => {
    const list: LocationSummaryDto[] = [];
    const index = new Map<string, number>();
    for (const g of groups) {
      if (g.collapsible && collapsedSet.has(g.key)) continue;
      for (const l of g.items)
        if (!unavailable(l)) {
          index.set(`${g.key}:${l.id}`, list.length);
          list.push(l);
        }
    }
    return { rows: list, rowIndex: index };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [groups, collapsedSet, moving?.join(',')]);

  // Clamped while rendering (not in an effect) so it can't race the reset to the top below.
  const active = Math.max(0, Math.min(activeIndex, rows.length - 1));

  // Keyboard moves (and a fresh list) bring the highlight into view; a mouse hover never scrolls the list.
  const scrollToActive = useRef(false);
  useEffect(() => {
    scrollToActive.current = true;
    setActive(0);
  }, [search, showBlocked, open, typeFilter, gameFilter, siteFilter, groupBy]);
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

  const showSiteDetails = multiSite;
  const rowDetails = (g: PickerGroup, l: LocationSummaryDto) =>
    [g.showType && typeLabel(l), showSiteDetails && g.showSite && l.siteName, l.game && gameName(l.game)]
      .filter(Boolean)
      .join(' · ');

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm">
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
        <Stack direction="row" spacing={1} alignItems="center" sx={{ mb: 1 }}>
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
          />
          <Tooltip title={t('dialogs.locationPicker.filters')}>
            <IconButton
              aria-label={t('dialogs.locationPicker.filters')}
              aria-pressed={prefs.showFilters}
              color={prefs.showFilters ? 'primary' : 'default'}
              onClick={() => setPrefs({ showFilters: !prefs.showFilters })}
            >
              <Badge badgeContent={filterCount} color="primary">
                <FilterListIcon />
              </Badge>
            </IconButton>
          </Tooltip>
        </Stack>
        <Collapse in={prefs.showFilters} unmountOnExit>
          <Stack spacing={0.75} sx={{ mb: 1.5 }}>
            {typeOptions.length > 1 && (
              <FilterChips label={t('common.labels.type')} options={typeOptions} selected={typeFilter} onChange={setTypeFilter} />
            )}
            {gameOptions.length > 1 && (
              <FilterChips label={t('common.labels.game')} options={gameOptions} selected={gameFilter} onChange={setGameFilter} />
            )}
            {multiSite && siteOptions.length > 1 && (
              <FilterChips label={t('dialogs.locationPicker.site')} options={siteOptions} selected={siteFilter} onChange={setSiteFilter} />
            )}
            <Stack direction="row" spacing={1} alignItems="center">
              {multiSite && (
                <>
                  <Typography variant="caption" color="text.secondary" sx={{ width: 56, flexShrink: 0 }}>
                    {t('dialogs.locationPicker.groupBy')}
                  </Typography>
                  <ToggleButtonGroup
                    size="small"
                    exclusive
                    value={groupBy}
                    onChange={(_, v: GroupBy | null) => v && setPrefs({ groupBy: v })}
                  >
                    <ToggleButton value="type" sx={{ py: 0.25 }}>
                      {t('dialogs.locationPicker.groupByType')}
                    </ToggleButton>
                    <ToggleButton value="site" sx={{ py: 0.25 }}>
                      {t('dialogs.locationPicker.groupBySite')}
                    </ToggleButton>
                  </ToggleButtonGroup>
                </>
              )}
              {filterCount > 0 && (
                <Button size="small" onClick={clearFilters} sx={{ ml: 'auto !important' }}>
                  {t('dialogs.locationPicker.clearFilters')}
                </Button>
              )}
            </Stack>
          </Stack>
        </Collapse>
        {isLoading ? (
          <Stack alignItems="center" sx={{ py: 3 }}>
            <CircularProgress size={24} />
          </Stack>
        ) : groups.length === 0 ? (
          <Typography variant="body2" color="text.secondary" sx={{ py: 2 }}>
            {t('dialogs.locationPicker.noMatches')}
          </Typography>
        ) : (
          <List ref={listRef} dense disablePadding sx={{ maxHeight: '60vh', overflowY: 'auto' }}>
            {groups.map((g) => {
              const collapsed = g.collapsible && collapsedSet.has(g.key);
              const heading = (
                <>
                  {g.collapsible && (
                    <ExpandMoreIcon
                      fontSize="small"
                      sx={{ mr: 0.5, transition: 'transform 150ms', transform: collapsed ? 'rotate(-90deg)' : 'none' }}
                    />
                  )}
                  <span>{g.heading}</span>
                  <Typography component="span" variant="caption" color="text.secondary" sx={{ ml: 0.75 }}>
                    {fmt.number(g.items.length)}
                  </Typography>
                </>
              );
              return (
                <li key={g.key}>
                  <ul style={{ padding: 0 }}>
                    {/* Sticky, so the group in view is always named; the overlay matches the dialog's paper in dark mode. */}
                    <ListSubheader
                      disableGutters
                      sx={{
                        bgcolor: 'background.paper',
                        backgroundImage: 'var(--Paper-overlay)',
                        lineHeight: `${HEADING_HEIGHT}px`,
                        zIndex: 1,
                      }}
                    >
                      {g.collapsible ? (
                        <ButtonBase
                          onClick={() => toggleCollapsed(g.key)}
                          aria-expanded={!collapsed}
                          sx={{
                            width: '100%',
                            justifyContent: 'flex-start',
                            px: 0.5,
                            height: HEADING_HEIGHT,
                            borderRadius: 1,
                            font: 'inherit',
                            color: 'inherit',
                            '&:hover': { bgcolor: 'action.hover' },
                          }}
                        >
                          {heading}
                        </ButtonBase>
                      ) : (
                        <Stack direction="row" alignItems="center" sx={{ px: 1, height: HEADING_HEIGHT }}>
                          {heading}
                        </Stack>
                      )}
                    </ListSubheader>
                    {!collapsed &&
                      g.items.map((l) => {
                        const blocked = unavailable(l);
                        const refusal = refused(l).length > 0;
                        const row = rowIndex.get(`${g.key}:${l.id}`);
                        const favorite = favoriteSet.has(l.id);
                        const details = rowDetails(g, l);
                        const button = (
                          <ListItemButton
                            key={l.id}
                            data-row={row}
                            disabled={blocked}
                            selected={row === active}
                            onClick={() => pick(l)}
                            onMouseMove={() => row != null && row !== active && setActive(row)}
                            sx={{
                              borderRadius: 1,
                              scrollMarginTop: HEADING_HEIGHT,
                              // Indented under the heading so the groups read as sections.
                              ml: 4,
                              pl: 1.5,
                              pr: 0.5,
                              '&:hover .fav-toggle, &.Mui-selected .fav-toggle, & .fav-toggle:focus-visible': { opacity: 1 },
                            }}
                          >
                            <Stack direction="row" spacing={1} alignItems="center" sx={{ width: '100%' }}>
                              <Stack sx={{ flexGrow: 1, minWidth: 0 }}>
                                <Typography variant="body2" noWrap>
                                  {l.name}
                                </Typography>
                                {refusal && <Typography variant="caption">{whyNot(l)}</Typography>}
                                {details && (
                                  <Typography variant="caption" color="text.secondary" noWrap>
                                    {details}
                                  </Typography>
                                )}
                              </Stack>
                              {l.lanes?.length >= 2 && (
                                <Chip
                                  size="small"
                                  variant="outlined"
                                  label={t('locations.lanes.count', { count: l.lanes.length, countText: fmt.number(l.lanes.length) })}
                                />
                              )}
                              <Typography
                                variant="caption"
                                color="text.secondary"
                                title={t('dialogs.locationPicker.cardCount', { count: l.cardCount, countText: fmt.number(l.cardCount) })}
                              >
                                {fmt.number(l.cardCount)}
                              </Typography>
                              <IconButton
                                size="small"
                                className="fav-toggle"
                                aria-label={t(favorite ? 'dialogs.locationPicker.removeFavorite' : 'dialogs.locationPicker.addFavorite')}
                                aria-pressed={favorite}
                                onMouseDown={(e) => e.stopPropagation()}
                                onClick={(e) => {
                                  e.stopPropagation();
                                  toggleFavorite(l.id);
                                }}
                                // A starred location always shows its star; the empty star appears on hover (always, faintly, on touch).
                                sx={{ opacity: favorite ? 1 : canHover ? 0 : 0.5, p: 0.25 }}
                              >
                                {favorite ? (
                                  <StarIcon fontSize="small" sx={{ color: 'warning.main' }} />
                                ) : (
                                  <StarBorderIcon fontSize="small" />
                                )}
                              </IconButton>
                            </Stack>
                          </ListItemButton>
                        );
                        // A disabled row takes no pointer events, so the reason hangs on a wrapper.
                        return blocked ? (
                          <Tooltip key={l.id} title={whyNot(l)}>
                            <div>{button}</div>
                          </Tooltip>
                        ) : (
                          button
                        );
                      })}
                  </ul>
                </li>
              );
            })}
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
            departments={moving}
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
