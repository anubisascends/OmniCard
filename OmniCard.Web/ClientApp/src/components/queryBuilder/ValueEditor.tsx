import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Autocomplete,
  Chip,
  IconButton,
  InputAdornment,
  MenuItem,
  Stack,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Tooltip,
} from '@mui/material';
import PlaceIcon from '@mui/icons-material/Place';
import { api } from '../../api/client';
import type { SearchFieldDto } from '../../api/types';
import { languageName } from '../../lib/languageName';
import { SelectField } from '../SelectField';
import { LocationPickerDialog } from '../dialogs/LocationPickerDialog';
import { allowsMany, isDateValue } from './queryModel';

interface Option {
  value: string;
  label: string;
}

const STALE = 5 * 60 * 1000;

/**
 * The value box of one rule, shaped by the field's kind: a pick list (sets, tags, conditions, flags,
 * languages, a game's own values), a number/money/date input, WUBRG toggles, or plain text with catalog
 * suggestions. Several values are allowed where the rule means "is any of".
 */
export function ValueEditor({
  field,
  fieldName,
  op,
  values,
  game,
  error,
  onChange,
  onOpChange,
}: {
  field: SearchFieldDto | undefined;
  fieldName: string;
  op: string;
  values: string[];
  game: string | undefined;
  error?: boolean;
  onChange: (values: string[]) => void;
  /** Picking a whole location name switches to an exact match. */
  onOpChange: (op: string) => void;
}) {
  const { t } = useTranslation();
  const kind = field?.valueKind ?? 'text';
  const many = allowsMany(field, op);
  const first = values[0] ?? '';
  const label = t('search.builder.value');

  // ---- option sources (each only fetched for the kind that needs it)
  const sets = useQuery({
    queryKey: ['sets', game],
    queryFn: () => api.sets(game!),
    enabled: kind === 'set' && !!game,
    staleTime: STALE,
  });
  const tags = useQuery({ queryKey: ['tags'], queryFn: api.tags, enabled: kind === 'tag', staleTime: STALE });
  const languages = useQuery({
    queryKey: ['cardLanguages'],
    queryFn: api.cardLanguages,
    enabled: kind === 'language',
    staleTime: STALE,
  });
  const locations = useQuery({
    queryKey: ['locations', game],
    queryFn: () => api.locations(game),
    enabled: kind === 'location',
    staleTime: STALE,
  });
  const wantsSuggestions =
    !!field && (kind === 'rarity' || fieldName === 'lane' || (field.kind === 'game' && (kind === 'text' || kind === 'choice')));
  const suggestions = useQuery({
    queryKey: ['searchValues', game ?? 'all', fieldName],
    queryFn: () => api.searchValues(game, fieldName),
    enabled: wantsSuggestions,
    staleTime: STALE,
  });

  const options: Option[] = useMemo(() => {
    const plain = (vs: string[]) => vs.map((v) => ({ value: v, label: v }));
    switch (kind) {
      case 'set':
        return (sets.data ?? []).map((s) => ({ value: s.setCode, label: `${s.setName} (${s.setCode})` }));
      case 'tag':
        return (tags.data ?? []).map((tg) => ({ value: tg.name, label: tg.name }));
      case 'language': {
        const codes = game
          ? (languages.data?.[game] ?? [])
          : [...new Set(Object.values(languages.data ?? {}).flat())];
        return codes.map((c) => ({ value: c, label: `${languageName(t, c)} (${c})` }));
      }
      case 'location':
        return [...new Set((locations.data ?? []).map((l) => l.name))]
          .sort((a, b) => a.localeCompare(b))
          .map((n) => ({ value: n, label: n }));
      default: {
        const fromServer = suggestions.data ?? [];
        const fixed = field?.choices ?? [];
        return plain([...new Set([...fixed, ...fromServer])]);
      }
    }
  }, [kind, sets.data, tags.data, languages.data, locations.data, suggestions.data, field, game, t]);

  // ---- numbers, money, dates, colours, yes/no
  if (kind === 'number' || kind === 'money') {
    return (
      <TextField
        size="small"
        label={label}
        value={first}
        error={error}
        onChange={(e) => onChange([e.target.value])}
        inputProps={{ inputMode: 'decimal' }}
        InputProps={kind === 'money' ? { startAdornment: <InputAdornment position="start">$</InputAdornment> } : undefined}
        sx={{ width: 140 }}
      />
    );
  }
  if (kind === 'date') return <DateValue value={first} error={error} onChange={(v) => onChange([v])} />;
  if (kind === 'color' && (!game || game === 'Mtg')) return <ColorValue value={first} onChange={(v) => onChange([v])} />;
  if (kind === 'boolean') {
    return (
      <SelectField size="small" label={label} value={first} onChange={(e) => onChange([String(e.target.value)])} sx={{ width: 140 }}>
        <MenuItem value="true">{t('common.actions.yes')}</MenuItem>
        <MenuItem value="false">{t('common.actions.no')}</MenuItem>
      </SelectField>
    );
  }

  // ---- lists and text: one Autocomplete, multi when the rule may hold several values
  const freeSolo = kind !== 'flag' && kind !== 'condition';
  const labelOf = (v: string) => options.find((o) => o.value.toLowerCase() === v.toLowerCase())?.label ?? v;
  const locationButton =
    kind === 'location' ? <LocationButton onPick={(name) => {
      onOpChange('=');
      onChange(many ? [...values.filter((v) => v.trim()), name] : [name]);
    }} /> : null;

  if (many) {
    const picked = values.filter((v) => v.trim().length > 0);
    return (
      <Stack direction="row" alignItems="center" sx={{ flex: '1 1 220px', minWidth: 200 }}>
        <Autocomplete
          multiple
          freeSolo={freeSolo}
          size="small"
          fullWidth
          options={options.map((o) => o.value)}
          getOptionLabel={labelOf}
          value={picked}
          autoHighlight
          filterSelectedOptions
          onChange={(_, v) => onChange(v.length ? (v as string[]) : [''])}
          renderTags={(vals, getTagProps) =>
            vals.map((v, i) => <Chip size="small" label={v} {...getTagProps({ index: i })} key={v} />)
          }
          renderInput={(p) => (
            <TextField
              {...p}
              label={label}
              error={error}
              placeholder={picked.length ? undefined : t('search.builder.valuePlaceholder')}
              onBlur={(e) => {
                // A typed value counts without pressing Enter.
                const typed = e.target.value.trim();
                if (freeSolo && typed && !picked.includes(typed)) onChange([...picked, typed]);
              }}
            />
          )}
          sx={{ flex: 1 }}
        />
        {locationButton}
      </Stack>
    );
  }

  return (
    <Stack direction="row" alignItems="center" sx={{ flex: '1 1 220px', minWidth: 200 }}>
      <Autocomplete
        freeSolo={freeSolo}
        size="small"
        fullWidth
        options={options.map((o) => o.value)}
        getOptionLabel={labelOf}
        value={first || null}
        inputValue={freeSolo ? first : undefined}
        autoHighlight={!freeSolo}
        onChange={(_, v) => onChange([(v as string | null) ?? ''])}
        onInputChange={freeSolo ? (_, v, reason) => reason !== 'reset' && onChange([v]) : undefined}
        renderInput={(p) => <TextField {...p} label={label} error={error} />}
        sx={{ flex: 1 }}
      />
      {locationButton}
    </Stack>
  );
}

/** A day, a month or a year — the search reads all three. */
function DateValue({ value, error, onChange }: { value: string; error?: boolean; onChange: (v: string) => void }) {
  const { t } = useTranslation();
  const detected: 'day' | 'month' | 'year' = /^\d{4}$/.test(value) ? 'year' : /^\d{4}-\d{1,2}$/.test(value) ? 'month' : 'day';
  const [unit, setUnit] = useState(detected);
  const pad = (n: string) => n.padStart(2, '0');
  // Inputs want zero-padded values; the search reads either.
  const inputValue =
    unit === 'day' && /^\d{4}-\d{1,2}-\d{1,2}$/.test(value)
      ? value.replace(/^(\d{4})-(\d{1,2})-(\d{1,2})$/, (_, y, m, d) => `${y}-${pad(m)}-${pad(d)}`)
      : unit === 'month' && /^\d{4}-\d{1,2}$/.test(value)
        ? value.replace(/^(\d{4})-(\d{1,2})$/, (_, y, m) => `${y}-${pad(m)}`)
        : unit === 'year'
          ? value
          : '';
  const switchTo = (next: 'day' | 'month' | 'year') => {
    setUnit(next);
    // Keep what carries over: 2024-03-15 → 2024-03 → 2024.
    const year = value.slice(0, 4);
    if (!isDateValue(value)) return;
    if (next === 'year') onChange(year);
    else if (next === 'month') onChange(/^\d{4}-\d{1,2}/.exec(value)?.[0] ?? `${year}-01`);
  };
  return (
    <Stack direction="row" spacing={1} alignItems="center">
      <SelectField
        size="small"
        label={t('search.builder.date.unit')}
        value={unit}
        onChange={(e) => switchTo(e.target.value as 'day' | 'month' | 'year')}
        sx={{ width: 110 }}
      >
        <MenuItem value="day">{t('search.builder.date.day')}</MenuItem>
        <MenuItem value="month">{t('search.builder.date.month')}</MenuItem>
        <MenuItem value="year">{t('search.builder.date.year')}</MenuItem>
      </SelectField>
      <TextField
        size="small"
        label={t('search.builder.value')}
        type={unit === 'day' ? 'date' : unit === 'month' ? 'month' : 'text'}
        value={inputValue}
        error={error}
        placeholder={unit === 'year' ? 'YYYY' : unit === 'month' ? 'YYYY-MM' : undefined}
        onChange={(e) => onChange(e.target.value)}
        InputLabelProps={{ shrink: true }}
        inputProps={unit === 'year' ? { inputMode: 'numeric', maxLength: 4 } : undefined}
        sx={{ width: unit === 'year' ? 110 : 170 }}
      />
    </Stack>
  );
}

const WUBRG = ['w', 'u', 'b', 'r', 'g'] as const;

/** MTG colours as toggles, plus colorless / multicolor. */
function ColorValue({ value, onChange }: { value: string; onChange: (v: string) => void }) {
  const { t } = useTranslation();
  const lower = value.toLowerCase();
  const special = lower === 'colorless' || lower === 'c' ? 'colorless' : lower === 'multicolor' || lower === 'm' ? 'multicolor' : null;
  const picked = special ? [] : WUBRG.filter((c) => lower.includes(c));
  return (
    <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
      <ToggleButtonGroup
        size="small"
        value={picked}
        onChange={(_, next: string[]) => onChange(WUBRG.filter((c) => next.includes(c)).join(''))}
      >
        {WUBRG.map((c) => (
          <ToggleButton key={c} value={c} aria-label={t(`search.builder.colors.${c}`)}>
            <Tooltip title={t(`search.builder.colors.${c}`)}>
              <span style={{ fontWeight: 700, width: 14, display: 'inline-block' }}>{c.toUpperCase()}</span>
            </Tooltip>
          </ToggleButton>
        ))}
      </ToggleButtonGroup>
      <ToggleButtonGroup size="small" exclusive value={special} onChange={(_, v: string | null) => onChange(v ?? '')}>
        <ToggleButton value="colorless">{t('search.builder.colors.colorless')}</ToggleButton>
        <ToggleButton value="multicolor">{t('search.builder.colors.multicolor')}</ToggleButton>
      </ToggleButtonGroup>
    </Stack>
  );
}

/** Opens the location picker; the picked location's name becomes the value. */
function LocationButton({ onPick }: { onPick: (name: string) => void }) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [open, setOpen] = useState(false);
  return (
    <>
      <Tooltip title={t('search.builder.pickLocation')}>
        <IconButton size="small" aria-label={t('search.builder.pickLocation')} onClick={() => setOpen(true)}>
          <PlaceIcon fontSize="small" />
        </IconButton>
      </Tooltip>
      {open && (
        <LocationPickerDialog
          open
          allowCreate={false}
          includeReadOnly
          title={t('search.builder.pickLocation')}
          onClose={() => setOpen(false)}
          onPick={async (id) => {
            setOpen(false);
            const all = await queryClient.fetchQuery({
              queryKey: ['locations', undefined],
              queryFn: () => api.locations(),
              staleTime: STALE,
            });
            const name = all.find((l) => l.id === id)?.name;
            if (name) onPick(name);
          }}
        />
      )}
    </>
  );
}
