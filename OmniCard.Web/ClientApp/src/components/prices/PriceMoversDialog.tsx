import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useQuery } from '@tanstack/react-query';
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
  MenuItem,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import { api } from '../../api/client';
import type { PriceMoverDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { SelectField } from '../SelectField';
import { dayToDate } from './PriceHistoryChart';

const WINDOWS = [1, 7, 30, 90] as const;
const DIRECTIONS = ['Both', 'Up', 'Down'] as const;
/** Bulk cards (Settings ▸ Pricing ▸ Bulk pricing): include, hide those bulk before and after, or only those that left bulk. */
const BULK_MODES = ['All', 'Hide', 'Left'] as const;
/** A listing this far under the new market price is flagged. */
const UNDER_MARKET = 0.9;

/** Held cards and sealed products whose market price moved most over a window (the top bar's game and site). */
export function PriceMoversDialog({
  open,
  onClose,
  game,
  siteId,
}: {
  open: boolean;
  onClose: () => void;
  game: string | undefined;
  siteId: number | undefined;
}) {
  const { t } = useTranslation();
  const [days, setDays] = useState<number>(7);
  const [minPercent, setMinPercent] = useState(10);
  const [direction, setDirection] = useState<(typeof DIRECTIONS)[number]>('Both');
  const [bulk, setBulk] = useState<(typeof BULK_MODES)[number]>('All');
  const params = { game: game ?? null, days, minPercent, direction, bulk, limit: 200, siteId: siteId ?? null };
  const query = useQuery({
    queryKey: ['priceMovers', params],
    queryFn: () => api.priceMovers(params),
    enabled: open,
  });

  return (
    <Dialog open={open} onClose={onClose} maxWidth="md" fullWidth>
      <DialogTitle>{t('collection.prices.moversTitle')}</DialogTitle>
      <DialogContent dividers>
        <Stack direction="row" spacing={2} sx={{ mb: 2 }} flexWrap="wrap" useFlexGap>
          <SelectField
            label={t('collection.prices.window')}
            size="small"
            value={days}
            onChange={(e) => setDays(Number(e.target.value))}
            sx={{ minWidth: 160 }}
          >
            {WINDOWS.map((d) => (
              <MenuItem key={d} value={d}>
                {t('collection.prices.lastDays', { count: d })}
              </MenuItem>
            ))}
          </SelectField>
          <SelectField
            label={t('collection.prices.direction')}
            size="small"
            value={direction}
            onChange={(e) => setDirection(e.target.value as (typeof DIRECTIONS)[number])}
            sx={{ minWidth: 160 }}
          >
            {DIRECTIONS.map((d) => (
              <MenuItem key={d} value={d}>
                {t(`collection.prices.directions.${d}`)}
              </MenuItem>
            ))}
          </SelectField>
          <SelectField
            label={t('collection.prices.bulk')}
            size="small"
            value={bulk}
            onChange={(e) => setBulk(e.target.value as (typeof BULK_MODES)[number])}
            sx={{ minWidth: 200 }}
          >
            {BULK_MODES.map((d) => (
              <MenuItem key={d} value={d}>
                {t(`collection.prices.bulkModes.${d}`)}
              </MenuItem>
            ))}
          </SelectField>
          <TextField
            label={t('collection.prices.minPercent')}
            size="small"
            type="number"
            value={minPercent}
            onChange={(e) => setMinPercent(Math.max(0, Number(e.target.value) || 0))}
            sx={{ width: 150 }}
            slotProps={{ htmlInput: { min: 0, step: 5 } }}
          />
        </Stack>
        {query.isLoading ? (
          <Box sx={{ display: 'flex', justifyContent: 'center', py: 3 }}>
            <CircularProgress size={24} />
          </Box>
        ) : query.isError ? (
          <Alert severity="error">{(query.error as Error).message}</Alert>
        ) : !query.data?.length ? (
          <Typography variant="body2" color="text.secondary">
            {t('collection.prices.noMovers')}
          </Typography>
        ) : (
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>{t('collection.prices.columns.card')}</TableCell>
                <TableCell align="right">{t('collection.prices.columns.was')}</TableCell>
                <TableCell align="right">{t('collection.prices.columns.now')}</TableCell>
                <TableCell align="right">{t('collection.prices.columns.change')}</TableCell>
                <TableCell align="right">{t('collection.prices.columns.copies')}</TableCell>
                <TableCell align="right">{t('collection.prices.columns.listedAt')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {query.data.map((m) => (
                <MoverRow key={`${m.kind}:${m.game}:${m.itemId}:${m.foil}`} mover={m} />
              ))}
            </TableBody>
          </Table>
        )}
        <Typography variant="caption" color="text.secondary" component="p" sx={{ mt: 2 }}>
          {t('collection.prices.moversHint')}
        </Typography>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.close')}</Button>
      </DialogActions>
    </Dialog>
  );
}

function MoverRow({ mover: m }: { mover: PriceMoverDto }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const under = m.listedPrice != null && m.listedPrice < m.newPrice * UNDER_MARKET;
  return (
    <TableRow hover>
      <TableCell>
        <Typography variant="body2" component="span">
          {m.name}
        </Typography>
        {m.foil && <Chip size="small" label={t('common.labels.foil')} sx={{ ml: 1 }} />}
        <Typography variant="caption" color="text.secondary" component="div">
          {[m.setName ?? m.setCode, m.collectorNumber ? `#${m.collectorNumber}` : null].filter(Boolean).join(' · ')}
        </Typography>
      </TableCell>
      <TableCell align="right">
        <Tooltip title={fmt.date(dayToDate(m.oldDate))}>
          <span>{fmt.money(m.oldPrice, 'USD')}</span>
        </Tooltip>
      </TableCell>
      <TableCell align="right">
        <Tooltip title={fmt.date(dayToDate(m.newDate))}>
          <span>{fmt.money(m.newPrice, 'USD')}</span>
        </Tooltip>
      </TableCell>
      <TableCell align="right" sx={{ color: m.changePercent > 0 ? 'success.main' : 'error.main', fontWeight: 600 }}>
        {m.changePercent > 0 ? '+' : ''}
        {fmt.percent(m.changePercent / 100)}
      </TableCell>
      <TableCell align="right">{fmt.number(m.copies)}</TableCell>
      <TableCell align="right">
        {m.listedPrice == null ? (
          '—'
        ) : (
          <Tooltip title={under ? t('collection.prices.underMarket') : ''}>
            <Box component="span" sx={{ color: under ? 'warning.main' : undefined, fontWeight: under ? 600 : undefined }}>
              {fmt.money(m.listedPrice, 'USD')}
              {m.listedCopies > 1 ? ` ×${fmt.number(m.listedCopies)}` : ''}
            </Box>
          </Tooltip>
        )}
      </TableCell>
    </TableRow>
  );
}
