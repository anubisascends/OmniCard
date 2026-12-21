import { useMemo, useState } from 'react';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  IconButton,
  LinearProgress,
  List,
  ListItemButton,
  ListItemIcon,
  ListItemText,
  MenuItem,
  Paper,
  Stack,
  Switch,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Tooltip,
  Typography,
  useTheme,
} from '@mui/material';
import { BarChart } from '@mui/x-charts';
import DownloadIcon from '@mui/icons-material/Download';
import PictureAsPdfIcon from '@mui/icons-material/PictureAsPdf';
import ReportProblemOutlinedIcon from '@mui/icons-material/ReportProblemOutlined';
import UndoIcon from '@mui/icons-material/Undo';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type {
  ShrinkageItemType,
  ShrinkagePeriod,
  ShrinkageReason,
  ShrinkageReportQuery,
  WriteOffDto,
  WriteOffTargetDto,
} from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { usePermissions } from '../../context/usePermissions';
import { SelectField } from '../SelectField';
import { GameSelector } from '../GameSelector';
import { SHRINKAGE_REASONS, WriteOffDialog } from '../inventory/WriteOffDialog';
import { parseDay } from './reportDates';
import { useReportLabels } from './useReportLabels';

/** Fixed series colors per reason (the app's chart palette, first three slots in order; checked for colour-blind
 * separation in light and dark). Color follows the reason, never its rank. */
const COLORS_LIGHT: Record<ShrinkageReason, string> = { Stolen: '#2a78d6', Lost: '#eb6834', Damaged: '#1baf7a' };
const COLORS_DARK: Record<ShrinkageReason, string> = { Stolen: '#3987e5', Lost: '#d95926', Damaged: '#199e70' };
const PERIODS: ShrinkagePeriod[] = ['day', 'week', 'month'];
const ITEM_TYPES: ShrinkageItemType[] = ['all', 'card', 'sealed'];

/**
 * Reports ▸ Shrinkage: copies recorded as stolen, lost or damaged, by when they went missing. Totals and the split by
 * reason, the trend per day/week/month (stacked by reason), the games and locations hit hardest and the ledger, with
 * filters, CSV/PDF export, Record shrinkage and Void (copies come back, the record stays). Voided records never count.
 */
export function ShrinkageReportTab({
  from,
  to,
  siteId,
  multiSite,
}: {
  from: string;
  to: string;
  siteId: number | undefined;
  multiSite: boolean;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const theme = useTheme();
  const labels = useReportLabels();
  const qc = useQueryClient();
  const { can } = usePermissions();
  const colors = theme.palette.mode === 'dark' ? COLORS_DARK : COLORS_LIGHT;

  const [period, setPeriod] = useState<ShrinkagePeriod>('month');
  const [reason, setReason] = useState<ShrinkageReason | ''>('');
  const [game, setGame] = useState('');
  const [itemType, setItemType] = useState<ShrinkageItemType>('all');
  const [location, setLocation] = useState('');
  const [includeVoided, setIncludeVoided] = useState(false);
  const [measure, setMeasure] = useState<'cost' | 'units'>('cost');
  const [pickOpen, setPickOpen] = useState(false);
  const [recordLots, setRecordLots] = useState<number[] | null>(null);
  const [voiding, setVoiding] = useState<WriteOffDto | null>(null);

  const query: ShrinkageReportQuery = {
    from,
    to,
    siteId,
    period,
    reason: reason || null,
    game: game || null,
    itemType,
    location: location || null,
    includeVoided,
  };
  const report = useQuery({
    queryKey: ['report-shrinkage', query],
    queryFn: () => api.reportShrinkage(query),
    placeholderData: keepPreviousData,
  });
  const data = report.data;

  const refresh = () => {
    qc.invalidateQueries({ queryKey: ['report-shrinkage'] });
    qc.invalidateQueries({ queryKey: ['report-write-offs'] });
    qc.invalidateQueries({ queryKey: ['collection'] });
    qc.invalidateQueries({ queryKey: ['inventory-products'] });
    qc.invalidateQueries({ queryKey: ['dashboard'] });
  };

  const periodLabel = (day: string) => {
    const d = parseDay(day);
    if (period === 'month') return fmt.date(d, { month: 'short', year: 'numeric' });
    if (period === 'week') return t('reports.sales.weekOf', { date: fmt.date(d, { month: 'short', day: 'numeric' }) });
    return fmt.date(d, { month: 'short', day: 'numeric' });
  };
  const reasonLabel = (r: string) => t(`inventory.writeOff.reasons.${r}`);
  const shownReasons = reason ? [reason] : SHRINKAGE_REASONS;

  const chart = useMemo(() => {
    if (!data) return null;
    const periods = data.periods;
    return {
      labels: periods.map((p) => periodLabel(p.period)),
      series: shownReasons.map((r) => ({
        id: r,
        label: reasonLabel(r),
        stack: 'total',
        color: colors[r],
        data: periods.map((p) => {
          const x = p.byReason.find((b) => b.reason === r);
          return measure === 'cost' ? (x?.cost ?? 0) : (x?.units ?? 0);
        }),
        valueFormatter: (v: number | null) => (measure === 'cost' ? fmt.money(v ?? 0) : fmt.number(v ?? 0)),
      })),
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [data, measure, colors, reason, period]);
  const anyLoss = (data?.totals.records ?? 0) > 0;

  const queryForExport: ShrinkageReportQuery = { ...query };
  // The void action / Voided mark leads, so it never scrolls out of sight on a narrow screen.
  const cols = ['status', 'occurred', 'reason', 'item', 'game', 'location', 'quantity', 'cost', 'market', 'note', ...(multiSite ? ['site'] : []), 'by'];

  return (
    <Stack spacing={2}>
      <Stack direction="row" alignItems="center" spacing={2} flexWrap="wrap" useFlexGap>
        <Typography variant="body2" color="text.secondary" sx={{ flex: 1, minWidth: 240 }}>
          {t('reports.shrinkage.help')}
        </Typography>
        {can('inventory.writeoff') && (
          <Button variant="contained" color="warning" startIcon={<ReportProblemOutlinedIcon />} onClick={() => setPickOpen(true)}>
            {t('reports.shrinkage.record')}
          </Button>
        )}
        <Button startIcon={<DownloadIcon />} component="a" href={api.reportShrinkageCsvUrl(queryForExport)}>
          {t('reports.exportCsv')}
        </Button>
        <Button startIcon={<PictureAsPdfIcon />} component="a" href={api.reportShrinkagePdfUrl(queryForExport)} target="_blank">
          {t('reports.shrinkage.exportPdf')}
        </Button>
      </Stack>

      {/* Filters: one row above the charts. */}
      <Stack direction="row" spacing={1.5} flexWrap="wrap" useFlexGap alignItems="center">
        <SelectField size="small" label={t('reports.sales.period')} value={period} onChange={(e) => setPeriod(e.target.value as ShrinkagePeriod)} sx={{ minWidth: 140 }}>
          {PERIODS.map((p) => (
            <MenuItem key={p} value={p}>{t(`reports.sales.periods.${p}`)}</MenuItem>
          ))}
        </SelectField>
        <SelectField size="small" label={t('reports.shrinkage.reason')} value={reason} onChange={(e) => setReason(e.target.value as ShrinkageReason | '')} sx={{ minWidth: 230 }}>
          <MenuItem value="">{t('reports.shrinkage.allReasons')}</MenuItem>
          {SHRINKAGE_REASONS.map((r) => (
            <MenuItem key={r} value={r}>{reasonLabel(r)}</MenuItem>
          ))}
        </SelectField>
        <GameSelector
          size="small"
          label={t('common.labels.game')}
          value={game}
          onChange={setGame}
          options={[{ value: '', label: t('reports.shrinkage.allGames'), italic: true }]}
          sx={{ minWidth: 180 }}
        />
        <SelectField size="small" label={t('reports.shrinkage.itemType')} value={itemType} onChange={(e) => setItemType(e.target.value as ShrinkageItemType)} sx={{ minWidth: 190 }}>
          {ITEM_TYPES.map((x) => (
            <MenuItem key={x} value={x}>{t(`reports.shrinkage.itemTypes.${x}`)}</MenuItem>
          ))}
        </SelectField>
        <SelectField size="small" label={t('reports.shrinkage.location')} value={location} onChange={(e) => setLocation(e.target.value as string)} sx={{ minWidth: 180 }}>
          <MenuItem value="">{t('reports.shrinkage.allLocations')}</MenuItem>
          {(data?.locations ?? []).map((l) => (
            <MenuItem key={l} value={l}>{l}</MenuItem>
          ))}
        </SelectField>
        <FormControlLabel
          control={<Switch checked={includeVoided} onChange={(e) => setIncludeVoided(e.target.checked)} />}
          label={t('reports.shrinkage.includeVoided')}
        />
      </Stack>

      {report.isFetching && <LinearProgress />}
      {report.error && <Alert severity="error">{(report.error as Error).message}</Alert>}

      {data && (
        <>
          {/* Headline numbers: the total, then each reason. */}
          <Stack direction="row" spacing={1.5} flexWrap="wrap" useFlexGap>
            <Kpi title={t('reports.shrinkage.kpi.total')} value={fmt.money(data.totals.cost)} sub={t('reports.shrinkage.kpi.units', { count: data.totals.units, countText: fmt.number(data.totals.units) })} />
            {data.byReason.map((r) => (
              <Kpi
                key={r.reason}
                title={reasonLabel(r.reason!)}
                marker={colors[r.reason as ShrinkageReason]}
                value={fmt.money(r.cost)}
                sub={t('reports.shrinkage.kpi.units', { count: r.units, countText: fmt.number(r.units) })}
              />
            ))}
            <Kpi title={t('reports.shrinkage.kpi.market')} value={fmt.money(data.totals.market)} sub={t('reports.shrinkage.kpi.marketHint')} />
          </Stack>
          {data.totals.missingCost > 0 && (
            <Alert severity="warning">{t('reports.shrinkage.missingCost', { count: data.totals.missingCost })}</Alert>
          )}
          {!anyLoss && <Alert severity="info">{t('reports.shrinkage.empty')}</Alert>}

          {anyLoss && chart && (
            <Paper variant="outlined" sx={{ p: 2 }}>
              <Stack direction="row" alignItems="center" sx={{ mb: 1 }}>
                <Typography variant="subtitle1" sx={{ flex: 1 }}>{t('reports.shrinkage.trend')}</Typography>
                <ToggleButtonGroup size="small" exclusive value={measure} onChange={(_, v) => v && setMeasure(v)}>
                  <ToggleButton value="cost">{t('reports.shrinkage.byCost')}</ToggleButton>
                  <ToggleButton value="units">{t('reports.shrinkage.byUnits')}</ToggleButton>
                </ToggleButtonGroup>
              </Stack>
              <Box sx={{ height: 280 }}>
                <BarChart
                  xAxis={[{ scaleType: 'band', data: chart.labels }]}
                  yAxis={[
                    {
                      valueFormatter: (v: number) =>
                        measure === 'cost'
                          ? fmt.number(v, { style: 'currency', currency: 'USD', notation: 'compact' })
                          : fmt.number(v, { notation: 'compact' }),
                    },
                  ]}
                  series={chart.series}
                  borderRadius={4}
                  grid={{ horizontal: true }}
                  margin={{ top: 40, right: 16, left: 64, bottom: 28 }}
                  sx={{
                    '& .MuiChartsAxis-tickLabel': { fill: theme.palette.text.secondary },
                    '& .MuiChartsAxis-line, & .MuiChartsAxis-tick': { stroke: theme.palette.divider },
                    '& .MuiChartsGrid-line': { stroke: theme.palette.divider },
                    '& .MuiBarElement-root': { stroke: theme.palette.background.paper, strokeWidth: 1 },
                  }}
                />
              </Box>
              {/* The same numbers as a table (the chart's colors are never the only way to read it). */}
              <TableContainer sx={{ mt: 1, maxHeight: 240 }}>
                <Table size="small" stickyHeader>
                  <TableHead>
                    <TableRow>
                      <TableCell>{t('reports.shrinkage.columns.period')}</TableCell>
                      {shownReasons.map((r) => (
                        <TableCell key={r} align="right">{reasonLabel(r)}</TableCell>
                      ))}
                      <TableCell align="right">{t('reports.shrinkage.columns.quantity')}</TableCell>
                      <TableCell align="right">{t('reports.shrinkage.columns.cost')}</TableCell>
                    </TableRow>
                  </TableHead>
                  <TableBody>
                    {data.periods.filter((p) => p.units > 0).map((p) => (
                      <TableRow key={p.period}>
                        <TableCell>{periodLabel(p.period)}</TableCell>
                        {shownReasons.map((r) => (
                          <TableCell key={r} align="right">{fmt.money(p.byReason.find((b) => b.reason === r)?.cost ?? 0)}</TableCell>
                        ))}
                        <TableCell align="right">{fmt.number(p.units)}</TableCell>
                        <TableCell align="right">{fmt.money(p.cost)}</TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </TableContainer>
            </Paper>
          )}

          {anyLoss && (
            <Stack direction={{ xs: 'column', md: 'row' }} spacing={2}>
              <TopTable title={t('reports.shrinkage.topGames')} rows={data.byGame.map((g) => ({ ...g, key: labels.game(g.key) }))} />
              <TopTable
                title={t('reports.shrinkage.topLocations')}
                rows={data.byLocation.map((g) => ({ ...g, key: g.key || t('reports.shrinkage.unplaced') }))}
              />
            </Stack>
          )}

          {data.rows.length > 0 && (
            <TableContainer component={Paper} variant="outlined">
              <Table size="small">
                <TableHead>
                  <TableRow>
                    {cols.map((c) => (
                      <TableCell
                        key={c}
                        align={['quantity', 'cost', 'market'].includes(c) ? 'right' : 'left'}
                        padding={c === 'status' ? 'checkbox' : 'normal'}
                        sx={{ whiteSpace: 'nowrap' }}
                      >
                        {t(`reports.shrinkage.columns.${c}`)}
                      </TableCell>
                    ))}
                  </TableRow>
                </TableHead>
                <TableBody>
                  {data.rows.map((w) => {
                    const voided = !!w.voidedAt;
                    const struck = voided ? { textDecoration: 'line-through', color: 'text.disabled' } : undefined;
                    return (
                      <TableRow key={w.id} hover>
                        <TableCell padding="checkbox" sx={{ whiteSpace: 'nowrap', pl: 1 }}>
                          {voided ? (
                            <Tooltip title={t('reports.shrinkage.voidedBy', { name: w.voidedByName ?? '', reason: w.voidReason ?? '', date: fmt.dateTime(w.voidedAt!) })}>
                              <Chip size="small" label={t('reports.shrinkage.voided')} />
                            </Tooltip>
                          ) : (
                            can('inventory.writeoff') && (
                              <Tooltip title={t('reports.shrinkage.void')}>
                                <IconButton size="small" aria-label={t('reports.shrinkage.void')} onClick={() => setVoiding(w)}>
                                  <UndoIcon fontSize="small" />
                                </IconButton>
                              </Tooltip>
                            )
                          )}
                        </TableCell>
                        <TableCell sx={{ whiteSpace: 'nowrap', ...struck }}>
                          <Tooltip title={fmt.dateTime(w.occurredAt)}>
                            <span>{fmt.date(w.occurredAt)}</span>
                          </Tooltip>
                        </TableCell>
                        <TableCell sx={struck}>{reasonLabel(w.reason)}</TableCell>
                        <TableCell sx={{ minWidth: 180, ...struck }}>
                          {w.productName}
                          {w.setCode && (
                            <Typography component="span" variant="caption" color="text.secondary"> · {w.setCode.toUpperCase()}</Typography>
                          )}
                        </TableCell>
                        <TableCell sx={{ minWidth: 100, ...struck }}>{labels.game(w.game)}</TableCell>
                        <TableCell sx={{ minWidth: 110, ...struck }}>{w.locationName ?? '—'}</TableCell>
                        <TableCell align="right" sx={struck}>{fmt.number(w.quantity)}</TableCell>
                        <TableCell align="right" sx={{ whiteSpace: 'nowrap', ...struck }}>
                          {w.missingCost ? (
                            <Tooltip title={t('reports.shrinkage.noCostHint')}>
                              <Chip size="small" variant="outlined" color="warning" label={t('reports.shrinkage.noCost')} />
                            </Tooltip>
                          ) : (
                            fmt.money(w.totalCost)
                          )}
                        </TableCell>
                        <TableCell align="right" sx={struck}>{w.unitMarket != null ? fmt.money(w.totalMarket) : '—'}</TableCell>
                        <TableCell sx={{ minWidth: 160, ...struck }}>{w.note}</TableCell>
                        {multiSite && <TableCell sx={struck}>{w.siteName}</TableCell>}
                        <TableCell sx={struck}>{w.createdByName}</TableCell>
                      </TableRow>
                    );
                  })}
                </TableBody>
              </Table>
            </TableContainer>
          )}
        </>
      )}

      <PickLotsDialog
        open={pickOpen}
        siteId={siteId}
        onClose={() => setPickOpen(false)}
        onPicked={(ids) => {
          setPickOpen(false);
          setRecordLots(ids);
        }}
      />
      <WriteOffDialog lotIds={recordLots} mode="shrinkage" onClose={() => setRecordLots(null)} onDone={refresh} />
      <VoidWriteOffDialog writeOff={voiding} onClose={() => setVoiding(null)} onDone={refresh} />
    </Stack>
  );
}

function Kpi({ title, value, sub, marker }: { title: string; value: string; sub?: string; marker?: string }) {
  return (
    <Paper variant="outlined" sx={{ p: 1.5, minWidth: 150, flex: '1 1 150px' }}>
      <Stack direction="row" spacing={0.75} alignItems="center">
        {marker && <Box sx={{ width: 10, height: 10, borderRadius: '2px', bgcolor: marker, flexShrink: 0 }} />}
        <Typography variant="overline" color="text.secondary" noWrap>{title}</Typography>
      </Stack>
      <Typography variant="h6">{value}</Typography>
      {sub && <Typography variant="caption" color="text.secondary">{sub}</Typography>}
    </Paper>
  );
}

function TopTable({ title, rows }: { title: string; rows: { key: string; units: number; cost: number }[] }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  return (
    <TableContainer component={Paper} variant="outlined" sx={{ flex: 1 }}>
      <Typography variant="subtitle2" sx={{ px: 2, pt: 1.5 }}>{title}</Typography>
      <Table size="small">
        <TableHead>
          <TableRow>
            <TableCell />
            <TableCell align="right">{t('reports.shrinkage.columns.quantity')}</TableCell>
            <TableCell align="right">{t('reports.shrinkage.columns.cost')}</TableCell>
          </TableRow>
        </TableHead>
        <TableBody>
          {rows.map((r) => (
            <TableRow key={r.key}>
              <TableCell>{r.key}</TableCell>
              <TableCell align="right">{fmt.number(r.units)}</TableCell>
              <TableCell align="right">{fmt.money(r.cost)}</TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </TableContainer>
  );
}

/** Record shrinkage from the report: find the copies (name, set, number, UPC or a card label), tick them, go on. */
function PickLotsDialog({
  open,
  siteId,
  onClose,
  onPicked,
}: {
  open: boolean;
  siteId: number | undefined;
  onClose: () => void;
  onPicked: (lotIds: number[]) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [text, setText] = useState('');
  const [search, setSearch] = useState('');
  const [picked, setPicked] = useState<Map<number, WriteOffTargetDto>>(new Map());
  const [wasOpen, setWasOpen] = useState(false);
  if (open !== wasOpen) setWasOpen(open);
  if (open && !wasOpen) {
    setText('');
    setSearch('');
    setPicked(new Map());
  }
  const found = useQuery({
    queryKey: ['write-off-search', search, siteId ?? null],
    queryFn: () => api.searchWriteOffTargets(search, siteId),
    enabled: open && search.trim().length > 0,
  });
  const toggle = (x: WriteOffTargetDto) =>
    setPicked((m) => {
      const next = new Map(m);
      if (next.has(x.lotId)) next.delete(x.lotId);
      else next.set(x.lotId, x);
      return next;
    });
  const rows = found.data ?? [];

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>{t('reports.shrinkage.pickTitle')}</DialogTitle>
      <DialogContent>
        <Stack spacing={1.5} sx={{ mt: 1 }}>
          <TextField
            autoFocus
            label={t('reports.shrinkage.pickSearch')}
            helperText={t('reports.shrinkage.pickHint')}
            value={text}
            onChange={(e) => setText(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === 'Enter') {
                e.preventDefault();
                setSearch(text.trim());
              }
            }}
            onBlur={() => setSearch(text.trim())}
          />
          {found.isFetching && <LinearProgress />}
          {found.error && <Alert severity="error">{(found.error as Error).message}</Alert>}
          {search && found.data && rows.length === 0 && <Alert severity="info">{t('reports.shrinkage.pickNone')}</Alert>}
          <List dense sx={{ maxHeight: 320, overflowY: 'auto' }}>
            {rows.map((x) => (
              <ListItemButton key={x.lotId} onClick={() => toggle(x)} disabled={x.free === 0}>
                <ListItemIcon>
                  <Checkbox edge="start" checked={picked.has(x.lotId)} tabIndex={-1} disableRipple />
                </ListItemIcon>
                <ListItemText
                  primary={x.name}
                  secondary={[
                    x.setCode?.toUpperCase(),
                    x.locationName,
                    t('inventory.writeOff.freeOf', { free: x.free, count: x.quantity }),
                    x.unitCost != null ? fmt.money(x.unitCost) : null,
                  ]
                    .filter(Boolean)
                    .join(' · ')}
                />
              </ListItemButton>
            ))}
          </List>
          {picked.size > 0 && (
            <Typography variant="body2" color="text.secondary">
              {t('reports.shrinkage.pickedCount', { count: picked.size })}
            </Typography>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={picked.size === 0} onClick={() => onPicked([...picked.keys()])}>
          {t('reports.shrinkage.pickContinue')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/** Void a write-off: its copies come back and it stops counting; the record stays, marked. */
export function VoidWriteOffDialog({
  writeOff,
  onClose,
  onDone,
}: {
  writeOff: WriteOffDto | null;
  onClose: () => void;
  onDone?: () => void;
}) {
  const { t } = useTranslation();
  const [reason, setReason] = useState('');
  const open = writeOff != null;
  const [wasOpen, setWasOpen] = useState(false);
  if (open !== wasOpen) setWasOpen(open);
  if (open && !wasOpen) setReason('');
  const save = useMutation({
    mutationFn: () => api.voidWriteOff(writeOff!.id, reason.trim()),
    onSuccess: () => {
      onDone?.();
      onClose();
    },
  });
  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>{t('reports.shrinkage.voidTitle')}</DialogTitle>
      <DialogContent>
        {writeOff && (
          <Stack spacing={2} sx={{ mt: 1 }}>
            <Typography variant="body2">
              {t('reports.shrinkage.voidBody', { count: writeOff.quantity, name: writeOff.productName })}
            </Typography>
            <TextField
              autoFocus
              required
              label={t('reports.shrinkage.voidReason')}
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              multiline
              minRows={2}
              slotProps={{ htmlInput: { maxLength: 500 } }}
            />
            {save.error && <Alert severity="error">{(save.error as Error).message}</Alert>}
          </Stack>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={!reason.trim() || save.isPending} onClick={() => save.mutate()}>
          {save.isPending ? t('common.states.saving') : t('reports.shrinkage.voidConfirm')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
