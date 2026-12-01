import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,
  MenuItem,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Typography,
} from '@mui/material';
import ArrowDownwardIcon from '@mui/icons-material/ArrowDownward';
import ArrowUpwardIcon from '@mui/icons-material/ArrowUpward';
import { api } from '../../api/client';
import type { LocationSummaryDto, MergeLocationsPreviewDto, MergeLocationsRequest } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { useIsPhone } from '../../lib/responsive';
import { SelectField } from '../SelectField';

/** One lane of a selected location (or the whole location when it has no lanes) and the merged lane it becomes. */
interface MergeRow {
  key: string;
  locationId: number;
  laneId: number;
  label: string;
  game: string | null;
  cardCount: number;
  laneName: string;
}

const MAX_NAME = 40;

/** The rows for the selected locations: the kept one's lanes first, then the others in selection order. */
function buildRows(locs: LocationSummaryDto[], keepId: number): MergeRow[] {
  const ordered = [...locs.filter((l) => l.id === keepId), ...locs.filter((l) => l.id !== keepId)];
  const rows = ordered.flatMap((l): Omit<MergeRow, 'laneName'>[] =>
    l.lanes.length >= 2
      ? l.lanes.map((lane) => ({
          key: `${l.id}-${lane.id}`,
          locationId: l.id,
          laneId: lane.id,
          label: `${l.name} ▸ ${lane.name}`,
          game: lane.game,
          cardCount: lane.cardCount,
        }))
      : [{ key: `${l.id}-0`, locationId: l.id, laneId: 0, label: l.name, game: l.game ?? null, cardCount: l.cardCount }],
  );
  return rows.map((r, i) => ({ ...r, laneName: String(i + 1) }));
}

/**
 * Locations ▸ Select ▸ Merge…: folds boxes / display cases (created to stand in for lanes) into one location
 * whose lanes they become. One of them is kept — its id, links and settings stay — and the others are deleted
 * once their cards have moved. Each source (or each lane of a source that already has lanes) is one row: its
 * place in the list numbers its lane (1, 2, 3…), the names can be changed, and rows given the same name share a
 * lane. Nothing changes until the preview is confirmed.
 */
export function MergeLocationsDialog({
  locs,
  onClose,
  onDone,
}: {
  locs: LocationSummaryDto[];
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const isPhone = useIsPhone();
  const qc = useQueryClient();
  // Lanes and counts across every game (the page's list may be narrowed to one).
  const all = useQuery({ queryKey: ['locations', undefined], queryFn: () => api.locations() });
  const fresh = useMemo(
    () => locs.map((l) => all.data?.find((a) => a.id === l.id) ?? l),
    [locs, all.data],
  );
  const games = useQuery({ queryKey: ['games'], queryFn: () => api.games() });
  const gameName = (id: string | null) => (id ? games.data?.find((g) => g.id === id)?.displayName ?? id : null);

  // The kept location: the one holding the most cards, by default.
  const [keepId, setKeepId] = useState(() => [...locs].sort((a, b) => b.cardCount - a.cardCount)[0].id);
  const [name, setName] = useState<string | null>(null);
  const [rows, setRows] = useState<MergeRow[] | null>(null);
  // Lane names follow the row order (1, 2, 3…) until one is typed.
  const [autoNames, setAutoNames] = useState(true);
  const [preview, setPreview] = useState<MergeLocationsPreviewDto | null>(null);

  const keep = fresh.find((l) => l.id === keepId)!;
  const shownRows = rows ?? (all.data ? buildRows(fresh, keepId) : []);
  const shownName = name ?? keep.name;

  const setKeep = (id: number) => {
    setKeepId(id);
    setRows(null);
    setAutoNames(true);
    setPreview(null);
  };
  const editRows = (next: MergeRow[]) => {
    setRows(autoNames ? next.map((r, i) => ({ ...r, laneName: String(i + 1) })) : next);
    setPreview(null);
  };
  const move = (index: number, delta: number) => {
    const to = index + delta;
    if (to < 0 || to >= shownRows.length) return;
    const next = [...shownRows];
    [next[index], next[to]] = [next[to], next[index]];
    editRows(next);
  };
  const rename = (key: string, laneName: string) => {
    setAutoNames(false);
    setRows(shownRows.map((r) => (r.key === key ? { ...r, laneName: laneName.slice(0, MAX_NAME) } : r)));
    setPreview(null);
  };

  const badName = (r: MergeRow) => !r.laneName.trim() || r.laneName.includes('"');
  const request = (): MergeLocationsRequest => ({
    locationIds: fresh.map((l) => l.id),
    keepId,
    name: shownName.trim() === keep.name ? null : shownName.trim(),
    lanes: shownRows.map((r) => ({ locationId: r.locationId, laneId: r.laneId, laneName: r.laneName.trim() })),
  });
  const laneCount = new Set(shownRows.map((r) => r.laneName.trim().toUpperCase())).size;

  const previewMut = useMutation({ mutationFn: () => api.locationsMergePreview(request()), onSuccess: setPreview });
  const merge = useMutation({
    mutationFn: () => api.locationsMerge(request()),
    onSuccess: (r) => {
      qc.invalidateQueries({ queryKey: ['locations'] });
      qc.invalidateQueries({ queryKey: ['location'] });
      qc.invalidateQueries({ queryKey: ['collection'] });
      onDone(t('locations.merge.done', { name: r.name, count: r.lanes.length, countText: fmt.number(r.lanes.length) }));
      onClose();
    },
  });
  const error = (merge.error ?? previewMut.error) as Error | null;

  return (
    <Dialog open onClose={merge.isPending ? undefined : onClose} maxWidth="md" fullWidth fullScreen={isPhone}>
      <DialogTitle>{t('locations.merge.title', { count: locs.length, countText: fmt.number(locs.length) })}</DialogTitle>
      <DialogContent>
        {!all.data ? (
          <Box sx={{ display: 'flex', justifyContent: 'center', py: 4 }}>
            <CircularProgress />
          </Box>
        ) : preview ? (
          <Stack spacing={2} sx={{ mt: 1 }}>
            <Typography variant="body2">
              {t('locations.merge.previewIntro', { name: preview.name })}
            </Typography>
            <Table size="small">
              <TableHead>
                <TableRow>
                  <TableCell>{t('locations.lanes.name')}</TableCell>
                  <TableCell>{t('common.labels.game')}</TableCell>
                  <TableCell>{t('locations.cardFilter.defaultSets')}</TableCell>
                  <TableCell align="right">{t('locations.columns.cards')}</TableCell>
                  <TableCell>{t('locations.merge.from')}</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {preview.lanes.map((l) => (
                  <TableRow key={l.name}>
                    <TableCell>{l.name}</TableCell>
                    <TableCell>{gameName(l.game) ?? t('locations.cardFilter.anyGame')}</TableCell>
                    <TableCell>{l.defaultSets.map((s) => s.toUpperCase()).join(', ')}</TableCell>
                    <TableCell align="right">{fmt.number(l.cardCount)}</TableCell>
                    <TableCell>{l.sources.join(', ')}</TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
            <Typography variant="body2" color="text.secondary">
              {t('locations.merge.moved', {
                count: preview.movedCards,
                countText: fmt.number(preview.movedCards),
                sealedText: fmt.number(preview.movedSealedLots),
              })}
            </Typography>
            {preview.repointed.length > 0 && (
              <Box>
                <Typography variant="body2">{t('locations.merge.repointedIntro')}</Typography>
                <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap sx={{ mt: 0.5 }}>
                  {preview.repointed.map((r, i) => (
                    <Chip
                      key={`${r.kind}-${i}`}
                      size="small"
                      variant="outlined"
                      label={t(`locations.merge.repoint.${r.kind}`, {
                        count: r.count,
                        countText: fmt.number(r.count),
                        detail: r.detail ?? '',
                        defaultValue: r.kind,
                      })}
                    />
                  ))}
                </Stack>
              </Box>
            )}
            <Alert severity="warning">
              {t('locations.merge.removedWarning', { names: preview.removed.join(', ') })}
            </Alert>
          </Stack>
        ) : (
          <Stack spacing={2} sx={{ mt: 1 }}>
            <Typography variant="body2" color="text.secondary">
              {t('locations.merge.intro')}
            </Typography>
            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
              <SelectField
                size="small"
                label={t('locations.merge.keep')}
                value={String(keepId)}
                onChange={(e) => setKeep(Number(e.target.value))}
                helperText={t('locations.merge.keepHelp')}
                sx={{ minWidth: 240 }}
              >
                {fresh.map((l) => (
                  <MenuItem key={l.id} value={String(l.id)}>
                    {l.name}
                  </MenuItem>
                ))}
              </SelectField>
              <TextField
                size="small"
                label={t('locations.merge.name')}
                value={shownName}
                onChange={(e) => {
                  setName(e.target.value);
                  setPreview(null);
                }}
                error={!shownName.trim()}
                sx={{ flexGrow: 1 }}
              />
            </Stack>
            <Typography variant="subtitle2">
              {t('locations.merge.lanesTitle', { count: laneCount, countText: fmt.number(laneCount) })}
            </Typography>
            <Typography variant="body2" color="text.secondary">
              {t('locations.merge.lanesHelp')}
            </Typography>
            <Stack spacing={1}>
              {shownRows.map((r, i) => (
                <Stack
                  key={r.key}
                  direction="row"
                  spacing={1}
                  alignItems="center"
                  sx={{ p: 0.5, border: 1, borderColor: 'divider', borderRadius: 1 }}
                >
                  <Stack>
                    <IconButton
                      size="small"
                      aria-label={t('locations.lanes.moveUp')}
                      disabled={i === 0}
                      onClick={() => move(i, -1)}
                    >
                      <ArrowUpwardIcon fontSize="small" />
                    </IconButton>
                    <IconButton
                      size="small"
                      aria-label={t('locations.lanes.moveDown')}
                      disabled={i === shownRows.length - 1}
                      onClick={() => move(i, 1)}
                    >
                      <ArrowDownwardIcon fontSize="small" />
                    </IconButton>
                  </Stack>
                  <Stack sx={{ flexGrow: 1, minWidth: 0 }}>
                    <Typography variant="body2" noWrap>
                      {r.label}
                    </Typography>
                    <Typography variant="caption" color="text.secondary" noWrap>
                      {[
                        t('locations.lanes.cardCount', { count: r.cardCount, countText: fmt.number(r.cardCount) }),
                        gameName(r.game),
                      ]
                        .filter(Boolean)
                        .join(' · ')}
                    </Typography>
                  </Stack>
                  <Typography variant="body2" color="text.secondary" aria-hidden>
                    →
                  </Typography>
                  <TextField
                    size="small"
                    label={t('locations.lanes.name')}
                    value={r.laneName}
                    onChange={(e) => rename(r.key, e.target.value)}
                    error={badName(r)}
                    sx={{ width: { xs: 110, sm: 160 } }}
                  />
                </Stack>
              ))}
            </Stack>
          </Stack>
        )}
        {error && (
          <Alert severity="error" sx={{ mt: 2 }}>
            {error.message}
          </Alert>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={merge.isPending}>
          {t('common.actions.cancel')}
        </Button>
        {preview ? (
          <>
            <Button onClick={() => setPreview(null)} disabled={merge.isPending}>
              {t('common.actions.back')}
            </Button>
            <Button variant="contained" color="warning" disabled={merge.isPending} onClick={() => merge.mutate()}>
              {t('locations.merge.confirm')}
            </Button>
          </>
        ) : (
          <Button
            variant="contained"
            disabled={!all.data || previewMut.isPending || !shownName.trim() || shownRows.some(badName)}
            onClick={() => previewMut.mutate()}
          >
            {t('locations.merge.review')}
          </Button>
        )}
      </DialogActions>
    </Dialog>
  );
}
