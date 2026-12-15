import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  InputAdornment,
  MenuItem,
  Stack,
  Switch,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import LockIcon from '@mui/icons-material/Lock';
import { api } from '../../api/client';
import type { RepriceCandidateDto, RepriceRunDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { SelectField } from '../SelectField';
import { RepriceRunLines } from './RepriceRunLines';

const CHANNELS = ['Manual', 'TcgPlayer', 'Ebay'] as const;
const DIRECTIONS = ['both', 'up', 'down'] as const;

const keyOf = (c: RepriceCandidateDto) => `${c.kind}:${c.id}`;

/**
 * Reprice: what the pricing rules say each active listing (mode `listings`) or each held sealed product's shelf
 * price (mode `products`) should cost, against what it costs now, for the top bar's game and site. The user picks
 * the changes to apply; TCGplayer listings change here and come back as a list to type in on TCGplayer.
 */
export function RepriceDialog({
  open,
  onClose,
  mode,
  game,
  siteId,
}: {
  open: boolean;
  onClose: () => void;
  mode: 'listings' | 'products';
  game: string | undefined;
  siteId: number | undefined;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const [channels, setChannels] = useState<string[]>([...CHANNELS]);
  const [includeLocked, setIncludeLocked] = useState(false);
  const [direction, setDirection] = useState<(typeof DIRECTIONS)[number]>('both');
  const [minChange, setMinChange] = useState(0);
  const [unchecked, setUnchecked] = useState<Set<string>>(new Set());
  const [result, setResult] = useState<RepriceRunDto | null>(null);

  const request = {
    game: game ?? null,
    siteId: siteId ?? null,
    listings: mode === 'listings',
    products: mode === 'products',
    channels: mode === 'listings' ? channels : null,
    includeLocked,
  };
  const preview = useQuery({
    queryKey: ['reprice-preview', request],
    queryFn: () => api.repricePreview(request),
    enabled: open && result === null && (mode === 'products' || channels.length > 0),
  });

  const shown = useMemo(
    () =>
      (preview.data?.changes ?? []).filter(
        (c) =>
          Math.abs(c.changePercent) * 100 >= minChange &&
          (direction === 'both' || (direction === 'up' ? c.newPrice > c.oldPrice : c.newPrice < c.oldPrice)),
      ),
    [preview.data, minChange, direction],
  );
  const chosen = shown.filter((c) => !unchecked.has(keyOf(c)));

  const apply = useMutation({
    mutationFn: () =>
      api.repriceApply(chosen.map((c) => ({ kind: c.kind, id: c.id, oldPrice: c.oldPrice, newPrice: c.newPrice }))),
    onSuccess: (run) => {
      setResult(run);
      qc.invalidateQueries({ queryKey: ['listings'] });
      qc.invalidateQueries({ queryKey: ['inventory-products'] });
      qc.invalidateQueries({ queryKey: ['reprice-runs'] });
    },
  });

  const close = () => {
    setResult(null);
    setUnchecked(new Set());
    apply.reset();
    onClose();
  };
  const toggle = (key: string) =>
    setUnchecked((prev) => {
      const next = new Set(prev);
      if (next.has(key)) next.delete(key);
      else next.add(key);
      return next;
    });
  const allChecked = shown.length > 0 && chosen.length === shown.length;
  const counts = preview.data;

  return (
    <Dialog open={open} onClose={close} maxWidth="lg" fullWidth>
      <DialogTitle>{mode === 'listings' ? t('sales.pricing.reprice.titleListings') : t('sales.pricing.reprice.titleProducts')}</DialogTitle>
      <DialogContent>
        {result ? (
          <Stack spacing={1.5}>
            <Alert severity={result.failed > 0 ? 'warning' : 'success'}>
              {t('sales.pricing.reprice.done', { count: result.changed, formatted: fmt.number(result.changed) })}
              {result.failed > 0 &&
                ` ${t('sales.pricing.reprice.failed', { count: result.failed, formatted: fmt.number(result.failed) })}`}
            </Alert>
            {result.manualUpdates > 0 && (
              <Alert severity="info">
                {t('sales.pricing.reprice.typeIn', { count: result.manualUpdates, formatted: fmt.number(result.manualUpdates) })}
              </Alert>
            )}
            <RepriceRunLines lines={result.lines.filter((l) => l.outcome !== 'changed')} />
          </Stack>
        ) : (
          <Stack spacing={1.5}>
            <Typography variant="body2" color="text.secondary">
              {mode === 'listings' ? t('sales.pricing.reprice.introListings') : t('sales.pricing.reprice.introProducts')}
            </Typography>
            <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap alignItems="center">
              {mode === 'listings' &&
                CHANNELS.map((c) => (
                  <Chip
                    key={c}
                    label={t(`common.channels.${c}`)}
                    color={channels.includes(c) ? 'primary' : 'default'}
                    variant={channels.includes(c) ? 'filled' : 'outlined'}
                    onClick={() => setChannels((prev) => (prev.includes(c) ? prev.filter((x) => x !== c) : [...prev, c]))}
                  />
                ))}
              <SelectField
                size="small"
                label={t('sales.pricing.reprice.direction')}
                value={direction}
                onChange={(e) => setDirection(e.target.value as (typeof DIRECTIONS)[number])}
                sx={{ minWidth: 150 }}
              >
                {DIRECTIONS.map((d) => (
                  <MenuItem key={d} value={d}>
                    {t(`sales.pricing.reprice.directions.${d}`)}
                  </MenuItem>
                ))}
              </SelectField>
              <TextField
                size="small"
                type="number"
                label={t('sales.pricing.reprice.minChange')}
                value={minChange}
                onChange={(e) => setMinChange(Math.max(0, Number(e.target.value) || 0))}
                sx={{ width: 170 }}
                slotProps={{
                  input: { endAdornment: <InputAdornment position="end">%</InputAdornment> },
                  htmlInput: { min: 0, step: 1 },
                }}
              />
              <FormControlLabel
                control={<Switch checked={includeLocked} onChange={(e) => setIncludeLocked(e.target.checked)} />}
                label={t('sales.pricing.reprice.includeLocked')}
              />
            </Stack>

            {preview.isLoading ? (
              <CircularProgress size={24} />
            ) : preview.isError ? (
              <Alert severity="error">{(preview.error as Error).message}</Alert>
            ) : counts ? (
              <>
                <Typography variant="body2" color="text.secondary">
                  {t('sales.pricing.reprice.counts', {
                    changes: fmt.number(shown.length),
                    unchanged: fmt.number(counts.unchanged),
                    noRule: fmt.number(counts.noRule),
                    noPrice: fmt.number(counts.noPrice),
                    locked: fmt.number(counts.locked),
                  })}
                  {counts.auctions > 0 && ` ${t('sales.pricing.reprice.auctions', { count: counts.auctions, formatted: fmt.number(counts.auctions) })}`}
                </Typography>
                {shown.length === 0 ? (
                  <Alert severity="info">{t('sales.pricing.reprice.nothing')}</Alert>
                ) : (
                  <Box sx={{ maxHeight: 460, overflow: 'auto' }}>
                    <Table size="small" stickyHeader>
                      <TableHead>
                        <TableRow>
                          <TableCell padding="checkbox">
                            <Checkbox
                              checked={allChecked}
                              indeterminate={!allChecked && chosen.length > 0}
                              onChange={() => setUnchecked(allChecked ? new Set(shown.map(keyOf)) : new Set())}
                              inputProps={{ 'aria-label': t('sales.pricing.reprice.selectAll') }}
                            />
                          </TableCell>
                          <TableCell>{t('common.labels.name')}</TableCell>
                          {mode === 'listings' && <TableCell>{t('common.labels.channel')}</TableCell>}
                          <TableCell align="right">{t('common.labels.quantity')}</TableCell>
                          <TableCell align="right">{t('sales.pricing.reprice.market')}</TableCell>
                          <TableCell align="right">{t('sales.pricing.reprice.now')}</TableCell>
                          <TableCell align="right">{t('sales.pricing.reprice.new')}</TableCell>
                          <TableCell align="right">{t('sales.pricing.reprice.change')}</TableCell>
                          <TableCell>{t('sales.pricing.reprice.rule')}</TableCell>
                        </TableRow>
                      </TableHead>
                      <TableBody>
                        {shown.map((c) => {
                          const key = keyOf(c);
                          const up = c.newPrice > c.oldPrice;
                          return (
                            <TableRow key={key} hover onClick={() => toggle(key)} sx={{ cursor: 'pointer' }}>
                              <TableCell padding="checkbox">
                                <Checkbox checked={!unchecked.has(key)} />
                              </TableCell>
                              <TableCell>
                                <Stack direction="row" spacing={0.5} alignItems="center">
                                  {c.locked && (
                                    <Tooltip title={t('sales.pricing.locked')}>
                                      <LockIcon fontSize="inherit" color="action" />
                                    </Tooltip>
                                  )}
                                  <span>{c.name}</span>
                                </Stack>
                                <Typography variant="caption" color="text.secondary">
                                  {[
                                    c.setCode?.toUpperCase(),
                                    c.number ? `#${c.number}` : null,
                                    c.condition,
                                    c.foil ? t('common.labels.foil') : null,
                                    c.siteName,
                                  ]
                                    .filter(Boolean)
                                    .join(' · ')}
                                </Typography>
                              </TableCell>
                              {mode === 'listings' && (
                                <TableCell>
                                  {c.channel ? t(`common.channels.${c.channel}`) : ''}
                                  {c.manual && (
                                    <Tooltip title={t('sales.pricing.reprice.manualHint')}>
                                      <Chip size="small" variant="outlined" label={t('sales.pricing.reprice.typeIn')} sx={{ ml: 0.5 }} />
                                    </Tooltip>
                                  )}
                                </TableCell>
                              )}
                              <TableCell align="right">{fmt.number(c.quantity)}</TableCell>
                              <TableCell align="right">{c.market != null ? fmt.money(c.market) : '—'}</TableCell>
                              <TableCell align="right">{fmt.money(c.oldPrice)}</TableCell>
                              <TableCell align="right">
                                <strong>{fmt.money(c.newPrice)}</strong>
                              </TableCell>
                              <TableCell align="right" sx={{ color: up ? 'success.main' : 'error.main' }}>
                                {c.oldPrice > 0 ? fmt.percent(c.changePercent) : '—'}
                              </TableCell>
                              <TableCell>
                                <Tooltip title={t(`sales.pricing.bases.${c.baseUsed}`)}>
                                  <span>{c.ruleName}</span>
                                </Tooltip>
                              </TableCell>
                            </TableRow>
                          );
                        })}
                      </TableBody>
                    </Table>
                  </Box>
                )}
              </>
            ) : null}
            {apply.isError && <Alert severity="error">{(apply.error as Error).message}</Alert>}
          </Stack>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={close}>{result ? t('common.actions.close') : t('common.actions.cancel')}</Button>
        {!result && (
          <Button variant="contained" disabled={chosen.length === 0 || apply.isPending} onClick={() => apply.mutate()}>
            {t('sales.pricing.reprice.apply', { count: chosen.length, formatted: fmt.number(chosen.length) })}
          </Button>
        )}
      </DialogActions>
    </Dialog>
  );
}
