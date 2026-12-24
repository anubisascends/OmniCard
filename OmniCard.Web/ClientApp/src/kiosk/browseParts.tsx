import { useEffect, useMemo, useState, type ReactNode } from 'react';
import {
  Box,
  Card,
  CardActionArea,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  IconButton,
  InputAdornment,
  MenuItem,
  Stack,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from '@mui/material';
import CloseIcon from '@mui/icons-material/Close';
import SearchIcon from '@mui/icons-material/Search';
import { useTranslation } from 'react-i18next';
import type { BrowseFiltersDto } from '../api/types';
import { CardImage } from '../components/CardImage';
import { SelectField } from '../components/SelectField';
import { useFormatters } from '../i18n/format';
import { languageName } from '../lib/languageName';

// What the customer kiosk (/kiosk) and the public browsing page (/browse) share: the search bar and filters,
// the card grid and the card details. Nothing here talks to a server or knows about pick lists; the kiosk
// passes its Add buttons in.

export const PAGE_SIZE = 48;

export type BrowseSort = 'name' | 'price-desc' | 'price-asc';

/** The filters as typed; '' = not filtered. */
export interface BrowseFilters {
  set: string;
  condition: string;
  rarity: string;
  minPrice: string;
  maxPrice: string;
}

export const NO_FILTERS: BrowseFilters = { set: '', condition: '', rarity: '', minPrice: '', maxPrice: '' };

/** One card of the grid. */
export interface BrowseCard {
  key: string;
  /** The store the copies are at, when that's worth saying. */
  siteName?: string | null;
  name: string;
  setName: string;
  setCode: string;
  number: string;
  rarity: string;
  condition: string;
  language: string;
  isFoil: boolean;
  foilType?: string | null;
  imageUri?: string | null;
  price?: number | null;
  available: number;
}

export function GameTabs({
  games,
  value,
  onChange,
}: {
  games: { id: string; name: string }[];
  value: string | null;
  onChange: (game: string) => void;
}) {
  if (games.length < 2) return null;
  return (
    <ToggleButtonGroup exclusive value={value} onChange={(_, v: string | null) => v && onChange(v)} sx={{ flexWrap: 'wrap' }}>
      {games.map((g) => (
        <ToggleButton key={g.id} value={g.id} sx={{ px: 3 }}>
          {g.name}
        </ToggleButton>
      ))}
    </ToggleButtonGroup>
  );
}

/** Raw cards or slabs: two lists, so a slab is never taken for a raw copy. */
export function KindTabs({ graded, onChange }: { graded: boolean; onChange: (graded: boolean) => void }) {
  const { t } = useTranslation();
  return (
    <ToggleButtonGroup
      exclusive
      value={graded}
      onChange={(_, v: boolean | null) => v !== null && onChange(v)}
      aria-label={t('kiosk.app.browse.kind')}
    >
      <ToggleButton value={false} sx={{ px: 3 }}>
        {t('kiosk.app.browse.raw')}
      </ToggleButton>
      <ToggleButton value={true} sx={{ px: 3 }}>
        {t('kiosk.app.browse.graded')}
      </ToggleButton>
    </ToggleButtonGroup>
  );
}

/** Search, sort and the set / condition / rarity / price filters. */
export function BrowseBar({
  search,
  onSearch,
  maxSearchLength,
  sort,
  onSort,
  filters,
  onFilters,
  options,
  showPrices,
  graded = false,
  children,
}: {
  search: string;
  onSearch: (search: string) => void;
  maxSearchLength?: number;
  sort: BrowseSort;
  onSort: (sort: BrowseSort) => void;
  filters: BrowseFilters;
  onFilters: (filters: BrowseFilters) => void;
  options?: BrowseFiltersDto;
  showPrices: boolean;
  /** Slabs: filtered by grade instead of condition. */
  graded?: boolean;
  /** More controls after the sort. */
  children?: ReactNode;
}) {
  const { t } = useTranslation();
  const set = (patch: Partial<BrowseFilters>) => onFilters({ ...filters, ...patch });
  const price = (field: 'minPrice' | 'maxPrice', label: string) => (
    <TextField
      type="number"
      label={label}
      value={filters[field]}
      onChange={(e) => set({ [field]: e.target.value })}
      inputProps={{ min: 0, max: 1_000_000, step: 'any', inputMode: 'decimal' }}
      sx={{ width: 140 }}
    />
  );
  return (
    <Stack spacing={2}>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
        <TextField
          fullWidth
          placeholder={t('kiosk.app.browse.search')}
          value={search}
          onChange={(e) => onSearch(e.target.value)}
          autoComplete="off"
          inputProps={{ 'aria-label': t('kiosk.app.browse.search'), maxLength: maxSearchLength }}
          InputProps={{
            startAdornment: (
              <InputAdornment position="start">
                <SearchIcon />
              </InputAdornment>
            ),
            endAdornment: search ? (
              <InputAdornment position="end">
                <IconButton onClick={() => onSearch('')} aria-label={t('common.actions.clear')}>
                  <CloseIcon />
                </IconButton>
              </InputAdornment>
            ) : undefined,
          }}
        />
        <SelectField
          label={t('kiosk.app.browse.sort')}
          value={sort}
          onChange={(e) => onSort(e.target.value as BrowseSort)}
          sx={{ minWidth: 220 }}
        >
          <MenuItem value="name">{t('kiosk.app.browse.sortName')}</MenuItem>
          {showPrices && <MenuItem value="price-desc">{t('kiosk.app.browse.sortPriceDesc')}</MenuItem>}
          {showPrices && <MenuItem value="price-asc">{t('kiosk.app.browse.sortPriceAsc')}</MenuItem>}
        </SelectField>
        {children}
      </Stack>
      <Stack direction="row" sx={{ flexWrap: 'wrap', gap: 2 }}>
        <SelectField
          label={t('kiosk.app.card.set')}
          value={filters.set}
          onChange={(e) => set({ set: e.target.value })}
          sx={{ minWidth: 220, flexGrow: { xs: 1, sm: 0 } }}
        >
          <MenuItem value="">{t('kiosk.app.browse.anySet')}</MenuItem>
          {options?.sets.map((s) => (
            <MenuItem key={s.name} value={s.name}>
              {s.code && s.code !== s.name ? `${s.name} (${s.code})` : s.name}
            </MenuItem>
          ))}
        </SelectField>
        <SelectField
          label={graded ? t('kiosk.app.card.grade') : t('kiosk.app.card.condition')}
          value={filters.condition}
          onChange={(e) => set({ condition: e.target.value })}
          sx={{ minWidth: 200 }}
        >
          <MenuItem value="">{graded ? t('kiosk.app.browse.anyGrade') : t('kiosk.app.browse.anyCondition')}</MenuItem>
          {options?.conditions.map((c) => (
            <MenuItem key={c} value={c}>
              {t(`common.conditions.${c}`, { defaultValue: c })}
            </MenuItem>
          ))}
        </SelectField>
        <SelectField
          label={t('kiosk.app.card.rarity')}
          value={filters.rarity}
          onChange={(e) => set({ rarity: e.target.value })}
          sx={{ minWidth: 160 }}
        >
          <MenuItem value="">{t('kiosk.app.browse.anyRarity')}</MenuItem>
          {options?.rarities.map((r) => (
            <MenuItem key={r} value={r}>
              {r}
            </MenuItem>
          ))}
        </SelectField>
        {showPrices && price('minPrice', t('kiosk.app.browse.minPrice'))}
        {showPrices && price('maxPrice', t('kiosk.app.browse.maxPrice'))}
      </Stack>
    </Stack>
  );
}

/** The filters as the server takes them: blanks left out, and prices that aren't usable numbers ignored. */
function filterParams(filters: BrowseFilters) {
  const price = (text: string) => {
    const n = Number(text);
    return text.trim() !== '' && Number.isFinite(n) && n >= 0 && n <= 1_000_000 ? n : undefined;
  };
  return {
    set: filters.set || undefined,
    condition: filters.condition || undefined,
    rarity: filters.rarity || undefined,
    minPrice: price(filters.minPrice),
    maxPrice: price(filters.maxPrice),
  };
}

export function CardGrid({ children }: { children: ReactNode }) {
  return <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: 'repeat(auto-fill, minmax(170px, 1fr))' }}>{children}</Box>;
}

function Availability({ card }: { card: BrowseCard }) {
  const { t } = useTranslation();
  return <>{card.available > 0 ? t('kiosk.app.browse.available', { count: card.available }) : t('kiosk.app.browse.soldOut')}</>;
}

export function CardTile({
  card,
  showPrice,
  onOpen,
  children,
}: {
  card: BrowseCard;
  showPrice: boolean;
  onOpen: () => void;
  /** Under the card, outside its clickable area (the kiosk's Add button). */
  children?: ReactNode;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  return (
    <Card variant="outlined" sx={{ display: 'flex', flexDirection: 'column' }}>
      <CardActionArea onClick={onOpen} sx={{ p: 1, flexGrow: 1, display: 'flex', flexDirection: 'column', alignItems: 'stretch' }}>
        <CardImage
          src={card.imageUri ?? undefined}
          alt={card.name}
          foil={card.isFoil}
          loading="lazy"
          wrapperSx={{ width: '100%' }}
          sx={{ width: '100%', aspectRatio: '0.716', objectFit: 'contain', borderRadius: 1 }}
        />
        <Typography variant="subtitle1" sx={{ mt: 1, fontWeight: 600, lineHeight: 1.2 }}>
          {card.name}
        </Typography>
        <Typography variant="body2" color="text.secondary" noWrap>
          {card.setCode} · {card.number}
        </Typography>
        <CardChips card={card} />
        {showPrice && (
          <Typography variant="h6" sx={{ mt: 0.5 }}>
            {card.price != null ? fmt.money(card.price) : t('kiosk.app.browse.noPrice')}
          </Typography>
        )}
        <Typography variant="body2" color={card.available > 0 ? 'text.secondary' : 'warning.main'}>
          <Availability card={card} />
        </Typography>
      </CardActionArea>
      {children}
    </Card>
  );
}

/** The slabs, one to a row: they differ in grade and price, not in looks. */
export function SlabList({ children }: { children: ReactNode }) {
  const { t } = useTranslation();
  return (
    <Stack spacing={1} role="list" aria-label={t('kiosk.app.browse.graded')}>
      {children}
    </Stack>
  );
}

export function SlabRow({
  card,
  showPrice,
  onOpen,
  children,
}: {
  card: BrowseCard;
  showPrice: boolean;
  onOpen: () => void;
  /** At the end of the row, outside its clickable area (the kiosk's Add button). */
  children?: ReactNode;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  return (
    <Card variant="outlined" role="listitem" sx={{ display: 'flex', flexDirection: { xs: 'column', sm: 'row' }, alignItems: { sm: 'center' } }}>
      <CardActionArea onClick={onOpen} sx={{ p: 1, display: 'flex', justifyContent: 'flex-start', gap: 2, minWidth: 0 }}>
        <CardImage
          src={card.imageUri ?? undefined}
          alt={card.name}
          foil={card.isFoil}
          loading="lazy"
          wrapperSx={{ flexShrink: 0 }}
          sx={{ width: 64, aspectRatio: '0.716', objectFit: 'contain', borderRadius: 0.5 }}
        />
        <Box sx={{ flexGrow: 1, minWidth: 0 }}>
          <Typography variant="subtitle1" sx={{ fontWeight: 600, lineHeight: 1.2 }}>
            {card.name}
          </Typography>
          <Typography variant="body2" color="text.secondary" noWrap>
            {[card.setName || card.setCode, card.number].filter(Boolean).join(' · ')}
          </Typography>
          <CardChips card={card} />
        </Box>
        {showPrice && (
          <Typography variant="h6" sx={{ whiteSpace: 'nowrap' }}>
            {card.price != null ? fmt.money(card.price) : t('kiosk.app.browse.noPrice')}
          </Typography>
        )}
      </CardActionArea>
      {children}
    </Card>
  );
}

/** Condition (a slab's grade), foil and language — plus, for copies kept at another site, which site. */
export function CardChips({ card }: { card: { condition: string; language: string; isFoil: boolean; siteName?: string | null } }) {
  const { t } = useTranslation();
  return (
    <Stack direction="row" sx={{ mt: 0.5, flexWrap: 'wrap', gap: 0.5 }}>
      <Chip size="small" label={t(`common.conditions.${card.condition}`, { defaultValue: card.condition })} />
      {card.isFoil && <Chip size="small" color="secondary" label={t('kiosk.app.browse.foil')} />}
      {card.language !== 'en' && <Chip size="small" variant="outlined" label={languageName(t, card.language)} />}
      {card.siteName && <Chip size="small" color="info" label={t('kiosk.app.browse.atSite', { name: card.siteName })} />}
    </Stack>
  );
}

export function CardDialog({
  card,
  showPrice,
  graded = false,
  onClose,
  note,
  actions,
}: {
  card: BrowseCard | null;
  showPrice: boolean;
  /** It's a slab: its condition is a grade. */
  graded?: boolean;
  onClose: () => void;
  /** Below the availability (the kiosk's "in your list"). */
  note?: ReactNode;
  actions?: ReactNode;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  if (!card) return null;
  const rows: [string, ReactNode][] = [
    [t('kiosk.app.card.set'), card.setCode ? `${card.setName} (${card.setCode})` : card.setName],
    [t('kiosk.app.card.number'), card.number],
    [t('kiosk.app.card.rarity'), card.rarity],
    [graded ? t('kiosk.app.card.grade') : t('kiosk.app.card.condition'), t(`common.conditions.${card.condition}`, { defaultValue: card.condition })],
    [t('kiosk.app.card.language'), languageName(t, card.language)],
    ...(card.siteName ? [[t('kiosk.app.card.site'), card.siteName] as [string, string]] : []),
  ];
  if (showPrice) rows.push([t('kiosk.app.card.price'), card.price != null ? fmt.money(card.price) : t('kiosk.app.browse.noPrice')]);

  return (
    <Dialog open onClose={onClose} maxWidth="md" fullWidth aria-labelledby="browse-card-title">
      <DialogTitle id="browse-card-title" sx={{ pr: 6 }}>
        {card.name}
        <IconButton onClick={onClose} sx={{ position: 'absolute', right: 8, top: 8 }} aria-label={t('common.actions.close')}>
          <CloseIcon />
        </IconButton>
      </DialogTitle>
      <DialogContent>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={3}>
          <CardImage
            src={card.imageUri ?? undefined}
            alt={card.name}
            foil={card.isFoil}
            wrapperSx={{ flexShrink: 0, alignSelf: 'center' }}
            sx={{ width: { xs: 260, sm: 320 }, aspectRatio: '0.716', objectFit: 'contain', borderRadius: 2 }}
          />
          <Stack spacing={1.5} sx={{ flexGrow: 1 }}>
            {rows.map(([label, value]) => (
              <Box key={label}>
                <Typography variant="body2" color="text.secondary">
                  {label}
                </Typography>
                <Typography variant="h6">{value || '—'}</Typography>
              </Box>
            ))}
            {card.isFoil && <Chip color="secondary" label={card.foilType || t('kiosk.app.browse.foil')} sx={{ alignSelf: 'flex-start' }} />}
            <Divider />
            <Typography>
              <Availability card={card} />
            </Typography>
            {note}
          </Stack>
        </Stack>
      </DialogContent>
      {actions && <DialogActions sx={{ p: 2, gap: 1 }}>{actions}</DialogActions>}
    </Dialog>
  );
}

/** The search and filters as last typed, once typing pauses. Going back to NO_FILTERS (another game was picked)
 *  counts at once, so the new game is never asked for the old one's set. */
export function useAsked(search: string, filters: BrowseFilters) {
  const typed = useMemo(() => ({ q: search.trim(), ...filterParams(filters) }), [search, filters]);
  const settled = useDebounced(typed, 300);
  return filters === NO_FILTERS ? { q: settled.q, ...filterParams(NO_FILTERS) } : settled;
}

function useDebounced<T>(value: T, ms: number): T {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced(value), ms);
    return () => window.clearTimeout(timer);
  }, [value, ms]);
  return debounced;
}
