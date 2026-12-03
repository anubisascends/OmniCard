import { useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,
  InputAdornment,
  MenuItem,
  Stack,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import ArrowDownwardIcon from '@mui/icons-material/ArrowDownward';
import ArrowUpwardIcon from '@mui/icons-material/ArrowUpward';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import RemoveIcon from '@mui/icons-material/Remove';
import { api } from '../../api/client';
import { QueryBuilderButton } from '../queryBuilder/QueryBuilderButton';
import { useQueryAutocomplete } from '../queryBuilder/useQueryAutocomplete';
import type { LocationLaneDto, LocationSummaryDto, SetInfoDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { useIsPhone } from '../../lib/responsive';
import { SelectField } from '../SelectField';
import { SetMultiSelect } from '../SetMultiSelect';
import { useDefaultSets } from '../locationCardFilter';

/** Most lanes a location can have (mirrors `StorageLane.MaxLanes`). */
const MAX_LANES = 50;
const MAX_NAME = 40;

/** A lane being edited: `id` is the existing lane's (0 = the virtual lane of a location without lanes), null
 *  for a new one; `key` keeps React rows stable while names change. */
interface DraftLane {
  key: string;
  id: number | null;
  name: string;
  game: string;
  sets: string[];
  ruleQuery: string | null;
  cardCount: number;
}

const nameKey = (s: string) => s.trim().toUpperCase();
let draftSeq = 0;
const toDraft = (l: LocationLaneDto): DraftLane => ({
  key: `lane-${l.id}-${draftSeq++}`,
  id: l.id,
  name: l.name,
  game: l.game ?? '',
  sets: l.defaultSets,
  ruleQuery: l.ruleQuery,
  cardCount: l.cardCount,
});

/** The next free numbered name: one past the highest number in use (so 1, 2, 3 → 4), skipping taken names. */
function nextLaneName(lanes: DraftLane[]): string {
  const taken = new Set(lanes.map((l) => nameKey(l.name)));
  const numbers = lanes.map((l) => Number(l.name.trim())).filter((n) => Number.isInteger(n) && n >= 0);
  let n = Math.max(lanes.length, ...numbers) + 1;
  while (taken.has(String(n))) n++;
  return String(n);
}

/**
 * Splits a box or display case into named lanes (or back into one). Each lane has its own game (a hard rule)
 * and default sets (a search default). Renaming a lane keeps its cards; the cards of a removed lane move to
 * the lane picked for them. When a location without lanes is split, its cards go to the first lane — or, when
 * a card's old section text names a lane, to that lane.
 */
export function LocationLanesDialog({
  open,
  loc,
  onClose,
  onSaved,
}: {
  open: boolean;
  loc: LocationSummaryDto;
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const isPhone = useIsPhone();
  const current = useQuery({
    queryKey: ['location-lanes', loc.id],
    queryFn: () => api.locationLanes(loc.id),
    enabled: open,
  });
  const games = useQuery({ queryKey: ['games'], queryFn: () => api.games(), enabled: open });
  const [lanes, setLanes] = useState<DraftLane[]>([]);
  // Where the cards of each removed lane go: removed lane id → draft key of the lane they move to.
  const [moves, setMoves] = useState<Record<number, string>>({});

  useEffect(() => {
    if (!open || !current.data) return;
    setLanes(current.data.lanes.map(toDraft));
    setMoves({});
  }, [open, current.data]);

  const original = current.data?.lanes ?? [];
  const keptIds = new Set(lanes.map((l) => l.id).filter((id): id is number => id != null));
  const removedWithCards = original.filter((l) => !keptIds.has(l.id) && l.cardCount > 0);

  const problems = useMemo(() => {
    const seen = new Map<string, number>();
    lanes.forEach((l) => seen.set(nameKey(l.name), (seen.get(nameKey(l.name)) ?? 0) + 1));
    return lanes.map((l) =>
      !l.name.trim()
        ? t('locations.lanes.errors.nameRequired')
        : l.name.includes('"')
          ? t('locations.lanes.errors.noQuotes')
          : (seen.get(nameKey(l.name)) ?? 0) > 1
            ? t('locations.lanes.errors.duplicate')
            : null,
    );
  }, [lanes, t]);

  const update = (key: string, patch: Partial<DraftLane>) =>
    setLanes((ls) => ls.map((l) => (l.key === key ? { ...l, ...patch } : l)));
  const addLane = () =>
    setLanes((ls) =>
      ls.length >= MAX_LANES
        ? ls
        : [
            ...ls,
            {
              key: `new-${draftSeq++}`,
              id: null,
              name: nextLaneName(ls),
              // A new lane starts like the last one: same game and sets (a box is usually one game).
              game: ls[ls.length - 1]?.game ?? '',
              sets: ls[ls.length - 1]?.sets ?? [],
              ruleQuery: null,
              cardCount: 0,
            },
          ],
    );
  const removeLane = (key: string) => setLanes((ls) => (ls.length <= 1 ? ls : ls.filter((l) => l.key !== key)));
  const setCount = (n: number) => {
    const target = Math.max(1, Math.min(MAX_LANES, n));
    setLanes((ls) => {
      let next = ls;
      while (next.length < target) {
        const last = next[next.length - 1];
        next = [
          ...next,
          { key: `new-${draftSeq++}`, id: null, name: nextLaneName(next), game: last?.game ?? '', sets: last?.sets ?? [], ruleQuery: null, cardCount: 0 },
        ];
      }
      return next.slice(0, target);
    });
  };
  const moveLane = (index: number, delta: number) =>
    setLanes((ls) => {
      const to = index + delta;
      if (to < 0 || to >= ls.length) return ls;
      const next = [...ls];
      [next[index], next[to]] = [next[to], next[index]];
      return next;
    });

  /** Offer: one lane per free-text section the cards already carry (the virtual lane becomes the first). */
  const legacy = current.data?.legacySections ?? [];
  const lanesFromSections = () => {
    const first = lanes[0];
    setLanes(
      legacy.map((s, i) => ({
        key: `legacy-${draftSeq++}`,
        id: i === 0 ? (first?.id ?? null) : null,
        name: s.name.replace(/"/g, '').slice(0, MAX_NAME),
        game: first?.game ?? '',
        sets: first?.sets ?? [],
        ruleQuery: null,
        cardCount: s.cardCount,
      })),
    );
  };

  const targetKeyFor = (laneId: number) => moves[laneId] ?? lanes[0]?.key;
  const save = useMutation({
    mutationFn: () =>
      api.locationSetLanes(loc.id, {
        lanes: lanes.map((l) => ({
          id: l.id,
          name: l.name.trim(),
          game: l.game || null,
          defaultSets: l.game ? l.sets : [],
          ruleQuery: l.game ? l.ruleQuery : null,
        })),
        moves: removedWithCards.map((r) => ({
          fromLaneId: r.id,
          toIndex: Math.max(0, lanes.findIndex((l) => l.key === targetKeyFor(r.id))),
        })),
      }),
    onSuccess: () => {
      onSaved();
      onClose();
    },
  });

  const gameOptions = games.data ?? [];
  const splitting = original.length === 1 && lanes.length >= 2;
  const merging = original.length >= 2 && lanes.length === 1;

  return (
    <Dialog open={open} onClose={onClose} maxWidth="md" fullWidth fullScreen={isPhone}>
      <DialogTitle>{t('locations.lanes.dialogTitle', { name: loc.name })}</DialogTitle>
      <DialogContent>
        {current.isLoading ? (
          <Box sx={{ display: 'flex', justifyContent: 'center', py: 4 }}>
            <CircularProgress />
          </Box>
        ) : (
          <Stack spacing={2} sx={{ mt: 1 }}>
            <Typography variant="body2" color="text.secondary">
              {t('locations.lanes.intro')}
            </Typography>
            <Stack direction="row" spacing={1} alignItems="center">
              <Typography variant="body2">{t('locations.lanes.countLabel')}</Typography>
              <IconButton
                size="small"
                aria-label={t('locations.lanes.fewer')}
                disabled={lanes.length <= 1}
                onClick={() => setCount(lanes.length - 1)}
              >
                <RemoveIcon fontSize="small" />
              </IconButton>
              <TextField
                size="small"
                type="number"
                value={lanes.length}
                onChange={(e) => {
                  const n = Number(e.target.value);
                  if (Number.isInteger(n) && n > 0) setCount(n);
                }}
                slotProps={{ htmlInput: { min: 1, max: MAX_LANES, 'aria-label': t('locations.lanes.countLabel') } }}
                sx={{ width: 80 }}
              />
              <IconButton
                size="small"
                aria-label={t('locations.lanes.more')}
                disabled={lanes.length >= MAX_LANES}
                onClick={() => setCount(lanes.length + 1)}
              >
                <AddIcon fontSize="small" />
              </IconButton>
            </Stack>

            {original.length === 1 && legacy.length > 1 && lanes.length === 1 && (
              <Alert
                severity="info"
                action={
                  <Button color="inherit" size="small" onClick={lanesFromSections}>
                    {t('locations.lanes.fromSections')}
                  </Button>
                }
              >
                {t('locations.lanes.legacyFound', {
                  sections: legacy.map((s) => `${s.name} (${fmt.number(s.cardCount)})`).join(', '),
                })}
              </Alert>
            )}

            <Stack spacing={1.5}>
              {lanes.map((lane, i) => (
                <Stack
                  key={lane.key}
                  direction={{ xs: 'column', sm: 'row' }}
                  spacing={1}
                  alignItems={{ xs: 'stretch', sm: 'flex-start' }}
                  sx={{ p: 1, border: 1, borderColor: 'divider', borderRadius: 1 }}
                >
                  <Stack direction="row" spacing={0.5} alignItems="flex-start" sx={{ flexShrink: 0 }}>
                    <Stack>
                      <IconButton
                        size="small"
                        aria-label={t('locations.lanes.moveUp')}
                        disabled={i === 0}
                        onClick={() => moveLane(i, -1)}
                      >
                        <ArrowUpwardIcon fontSize="small" />
                      </IconButton>
                      <IconButton
                        size="small"
                        aria-label={t('locations.lanes.moveDown')}
                        disabled={i === lanes.length - 1}
                        onClick={() => moveLane(i, 1)}
                      >
                        <ArrowDownwardIcon fontSize="small" />
                      </IconButton>
                    </Stack>
                    <TextField
                      size="small"
                      label={t('locations.lanes.name')}
                      value={lane.name}
                      onChange={(e) => update(lane.key, { name: e.target.value.slice(0, MAX_NAME) })}
                      error={!!problems[i]}
                      helperText={
                        problems[i] ??
                        (lane.cardCount > 0
                          ? t('locations.lanes.cardCount', { count: lane.cardCount, countText: fmt.number(lane.cardCount) })
                          : ' ')
                      }
                      sx={{ width: { xs: '100%', sm: 140 } }}
                    />
                  </Stack>
                  <SelectField
                    size="small"
                    label={t('common.labels.game')}
                    value={lane.game}
                    onChange={(e) => update(lane.key, { game: e.target.value, sets: [], ruleQuery: null })}
                    sx={{ width: { xs: '100%', sm: 200 }, flexShrink: 0 }}
                  >
                    <MenuItem value="">
                      <em>{t('locations.cardFilter.anyGame')}</em>
                    </MenuItem>
                    {(gameOptions.length ? gameOptions : lane.game ? [{ id: lane.game, displayName: lane.game }] : []).map(
                      (g) => (
                        <MenuItem key={g.id} value={g.id}>
                          {g.displayName}
                        </MenuItem>
                      ),
                    )}
                  </SelectField>
                  <Stack spacing={1} sx={{ flexGrow: 1, minWidth: 0 }}>
                    {lane.game ? (
                      <>
                        <LaneSetsField game={lane.game} codes={lane.sets} onChange={(sets) => update(lane.key, { sets })} />
                        <LaneRuleField
                          game={lane.game}
                          value={lane.ruleQuery ?? ''}
                          onChange={(query) => update(lane.key, { ruleQuery: query || null })}
                        />
                      </>
                    ) : (
                      <Typography variant="body2" color="text.secondary" sx={{ pt: 1 }}>
                        {t('locations.lanes.needsGame')}
                      </Typography>
                    )}
                  </Stack>
                  <Tooltip title={t('locations.lanes.remove')}>
                    <span>
                      <IconButton
                        aria-label={t('locations.lanes.remove')}
                        disabled={lanes.length <= 1}
                        onClick={() => removeLane(lane.key)}
                      >
                        <DeleteOutlineIcon />
                      </IconButton>
                    </span>
                  </Tooltip>
                </Stack>
              ))}
            </Stack>
            <Box>
              <Button startIcon={<AddIcon />} disabled={lanes.length >= MAX_LANES} onClick={addLane}>
                {t('locations.lanes.add')}
              </Button>
            </Box>

            {removedWithCards.length > 0 && lanes.length > 0 && (
              <Stack spacing={1}>
                <Typography variant="subtitle2">{t('locations.lanes.removedTitle')}</Typography>
                {removedWithCards.map((r) => (
                  <SelectField
                    key={r.id}
                    size="small"
                    label={t('locations.lanes.moveRemoved', {
                      name: r.name,
                      count: r.cardCount,
                      countText: fmt.number(r.cardCount),
                    })}
                    value={targetKeyFor(r.id) ?? ''}
                    onChange={(e) => setMoves((m) => ({ ...m, [r.id]: e.target.value }))}
                  >
                    {lanes.map((l) => (
                      <MenuItem key={l.key} value={l.key}>
                        {l.name || '—'}
                      </MenuItem>
                    ))}
                  </SelectField>
                ))}
              </Stack>
            )}

            {lanes.length >= 2 && (
              <Typography variant="caption" color="text.secondary">
                {t('locations.lanes.ruleHelp')}
              </Typography>
            )}
            {splitting && <Alert severity="info">{t('locations.lanes.splitNote')}</Alert>}
            {merging && <Alert severity="info">{t('locations.lanes.singleNote')}</Alert>}
            {current.isError && <Alert severity="error">{(current.error as Error).message}</Alert>}
            {save.isError && <Alert severity="error">{(save.error as Error).message}</Alert>}
          </Stack>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button
          variant="contained"
          disabled={save.isPending || !current.data || lanes.length === 0 || problems.some((p) => p)}
          onClick={() => save.mutate()}
        >
          {t('common.actions.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/** A lane's default sets as set codes, edited with the shared set picker. */
function LaneSetsField({ game, codes, onChange }: { game: string; codes: string[]; onChange: (codes: string[]) => void }) {
  const { t } = useTranslation();
  const { sets } = useDefaultSets(game, codes);
  return (
    <SetMultiSelect
      game={game}
      value={sets}
      onChange={(next: SetInfoDto[]) => onChange(next.map((s) => s.setCode))}
      label={t('locations.cardFilter.defaultSets')}
    />
  );
}

/** A lane's rule: a search box (lane-rule fields) with autocomplete and the query builder. */
function LaneRuleField({ game, value, onChange }: { game: string; value: string; onChange: (query: string) => void }) {
  const { t } = useTranslation();
  const ac = useQueryAutocomplete({ value, onChange, game, context: 'laneRule' });
  return (
    <>
      <TextField
        size="small"
        label={t('locations.lanes.rule')}
        placeholder={t('locations.lanes.rulePlaceholder')}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        inputRef={ac.inputRef}
        onKeyDown={(e) => ac.onKeyDown(e)}
        slotProps={{
          htmlInput: { maxLength: 500, ...ac.htmlInputProps },
          input: {
            endAdornment: (
              <InputAdornment position="end">
                <QueryBuilderButton edge="end" value={value} onApply={onChange} game={game} context="laneRule" />
              </InputAdornment>
            ),
          },
        }}
      />
      {ac.popup}
    </>
  );
}
