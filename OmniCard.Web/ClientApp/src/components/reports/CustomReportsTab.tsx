import { useEffect, useMemo, useRef, useState, type KeyboardEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import {
  Alert,
  Box,
  Button,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  Grid2 as Grid,
  List,
  ListItemButton,
  ListItemText,
  MenuItem,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TablePagination,
  TableRow,
  TableSortLabel,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import PlayArrowIcon from '@mui/icons-material/PlayArrow';
import SaveIcon from '@mui/icons-material/Save';
import DeleteIcon from '@mui/icons-material/Delete';
import PictureAsPdfIcon from '@mui/icons-material/PictureAsPdf';
import DownloadIcon from '@mui/icons-material/Download';
import TableChartIcon from '@mui/icons-material/TableChart';
import WarningAmberIcon from '@mui/icons-material/WarningAmber';
import { api } from '../../api/client';
import type {
  CustomReportDto,
  CustomReportResultDto,
  CustomReportSaveRequest,
  CustomReportsStateDto,
  DashboardColumnDto,
  ReportOrientation,
} from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { SelectField } from '../SelectField';
import { SqlEditor } from '../sql/SqlEditor';
import { SqlSchemaBrowser } from '../sql/SqlSchemaBrowser';

const ORIENTATIONS: ReportOrientation[] = ['Auto', 'Portrait', 'Landscape'];
const PAGE_SIZES = [25, 50, 100, 250];

interface Draft {
  name: string;
  description: string;
  database: string;
  sql: string;
  orientation: ReportOrientation;
}

const EMPTY: Draft = { name: '', description: '', database: 'main', sql: '', orientation: 'Auto' };

const draftOf = (r: CustomReportDto): Draft => ({
  name: r.name,
  description: r.description ?? '',
  database: r.database,
  sql: r.sql,
  orientation: r.orientation,
});

const sameDraft = (a: Draft, b: Draft) =>
  a.name.trim() === b.name.trim() &&
  a.description.trim() === b.description.trim() &&
  a.database === b.database &&
  a.sql.trim() === b.sql.trim() &&
  a.orientation === b.orientation;

/** Reports ▸ Custom SQL reports: saved read-only queries on the left; the picked one (or a new one) on the right
 * with its SQL, a Run button, the result as a sortable, paged table, and Print / CSV. Without `reports.sql` the
 * page only runs and prints the saved reports. */
export function CustomReportsTab() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const queryClient = useQueryClient();
  const state = useQuery({ queryKey: ['custom-reports'], queryFn: api.customReports });
  const [selectedId, setSelectedId] = useState<number | null>(null);
  const [draft, setDraft] = useState<Draft>(EMPTY);
  const [result, setResult] = useState<CustomReportResultDto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [showSchema, setShowSchema] = useState(false);
  const [confirmDelete, setConfirmDelete] = useState(false);
  const [pendingPick, setPendingPick] = useState<number | 'new' | null>(null);
  const [exporting, setExporting] = useState<'pdf' | 'csv' | null>(null);
  const [filter, setFilter] = useState('');
  const editorRef = useRef<HTMLTextAreaElement | null>(null);
  const runAbort = useRef<AbortController | null>(null);

  const data: CustomReportsStateDto | undefined = state.data;
  const canWrite = !!data?.canWriteSql;
  const selected = data?.reports.find((r) => r.id === selectedId) ?? null;
  const dirty = canWrite && !sameDraft(draft, selected ? draftOf(selected) : EMPTY);

  // The first saved report opens by itself for someone who can only run them.
  useEffect(() => {
    if (data && !canWrite && selectedId == null && data.reports.length > 0) {
      setSelectedId(data.reports[0].id);
      setDraft(draftOf(data.reports[0]));
    }
  }, [data, canWrite, selectedId]);

  const schema = useQuery({
    queryKey: ['custom-report-schema', draft.database],
    queryFn: () => api.customReportSchema(draft.database),
    enabled: showSchema && canWrite,
    staleTime: 5 * 60_000,
  });

  const run = useMutation({
    mutationFn: () => {
      runAbort.current?.abort();
      const abort = new AbortController();
      runAbort.current = abort;
      return api.customReportRun(
        canWrite ? { database: draft.database, sql: draft.sql } : { reportId: selectedId },
        abort.signal,
      );
    },
    onMutate: () => setError(null),
    onSuccess: (r) => setResult(r),
    onError: (e: Error) => {
      if (e.name !== 'AbortError') {
        setResult(null);
        setError(e.message);
      }
    },
  });

  const body = (): CustomReportSaveRequest => ({
    name: draft.name,
    description: draft.description || null,
    database: draft.database,
    sql: draft.sql,
    orientation: draft.orientation,
  });

  const save = useMutation({
    mutationFn: () => (selectedId == null ? api.customReportCreate(body()) : api.customReportUpdate(selectedId, body())),
    onMutate: () => setError(null),
    onSuccess: (saved) => {
      queryClient.setQueryData<CustomReportsStateDto>(['custom-reports'], (old) =>
        old ? { ...old, reports: [...old.reports.filter((r) => r.id !== saved.id), saved].sort(byName) } : old,
      );
      setSelectedId(saved.id);
      setDraft(draftOf(saved));
      setNotice(t('reports.custom.saved', { name: saved.name }));
    },
    onError: (e: Error) => setError(e.message),
  });

  const remove = useMutation({
    mutationFn: (id: number) => api.customReportDelete(id),
    onSuccess: (_, id) => {
      queryClient.setQueryData<CustomReportsStateDto>(['custom-reports'], (old) =>
        old ? { ...old, reports: old.reports.filter((r) => r.id !== id) } : old,
      );
      open('new', true);
    },
    onError: (e: Error) => setError(e.message),
  });

  const open = (target: number | 'new', force = false) => {
    if (!force && dirty) {
      setPendingPick(target);
      return;
    }
    runAbort.current?.abort();
    const report = target === 'new' ? null : data?.reports.find((r) => r.id === target) ?? null;
    setSelectedId(report?.id ?? null);
    setDraft(report ? draftOf(report) : { ...EMPTY, database: data?.databases[0]?.key ?? 'main' });
    setResult(null);
    setError(null);
    setPendingPick(null);
    if (target === 'new') requestAnimationFrame(() => editorRef.current?.focus());
  };

  const exportAs = async (format: 'pdf' | 'csv') => {
    setExporting(format);
    setError(null);
    try {
      await api.customReportExport(
        canWrite
          ? {
              reportId: selectedId,
              name: draft.name || t('reports.custom.untitled'),
              description: draft.description || null,
              database: draft.database,
              sql: draft.sql,
              orientation: draft.orientation,
              format,
            }
          : { reportId: selectedId, orientation: draft.orientation, format },
      );
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setExporting(null);
    }
  };

  const insert = (text: string) => {
    const el = editorRef.current;
    const start = el?.selectionStart ?? draft.sql.length;
    const end = el?.selectionEnd ?? draft.sql.length;
    setDraft((d) => ({ ...d, sql: d.sql.slice(0, start) + text + d.sql.slice(end) }));
    requestAnimationFrame(() => {
      el?.focus();
      el?.setSelectionRange(start + text.length, start + text.length);
    });
  };

  const canRun = canWrite ? draft.sql.trim().length > 0 : selectedId != null;
  const canSave = canWrite && draft.name.trim().length > 0 && draft.sql.trim().length > 0 && (dirty || selectedId == null);

  const onKeyDown = (e: KeyboardEvent<HTMLTextAreaElement>) => {
    if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) {
      e.preventDefault();
      if (canRun) run.mutate();
    } else if (e.key === 's' && (e.ctrlKey || e.metaKey)) {
      e.preventDefault();
      if (canSave) save.mutate();
    }
  };

  const shown = useMemo(() => {
    const words = filter.trim().toLowerCase();
    return (data?.reports ?? []).filter((r) => !words || r.name.toLowerCase().includes(words));
  }, [data, filter]);

  if (state.isLoading) return <CircularProgress />;
  if (state.error) return <Alert severity="error">{(state.error as Error).message}</Alert>;
  if (!data) return null;

  return (
    <Box>
      <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
        {t(canWrite ? 'reports.custom.intro' : 'reports.custom.introReadOnly', {
          rows: fmt.number(data.maxRows),
          seconds: fmt.number(data.timeoutSeconds),
        })}
      </Typography>
      <Grid container spacing={2}>
        <Grid size={{ xs: 12, md: 3 }}>
          <Paper variant="outlined" sx={{ p: 1 }}>
            <Stack direction="row" alignItems="center" spacing={1} sx={{ mb: 1 }}>
              <Typography variant="subtitle2" sx={{ flex: 1, pl: 1 }}>
                {t('reports.custom.savedReports')}
              </Typography>
              {canWrite && (
                <Button size="small" startIcon={<AddIcon />} onClick={() => open('new')}>
                  {t('reports.custom.new')}
                </Button>
              )}
            </Stack>
            {data.reports.length > 6 && (
              <TextField
                size="small"
                fullWidth
                placeholder={t('common.actions.search')}
                value={filter}
                onChange={(e) => setFilter(e.target.value)}
                sx={{ mb: 1 }}
              />
            )}
            {data.reports.length === 0 ? (
              <Typography variant="body2" color="text.secondary" sx={{ p: 1 }}>
                {t(canWrite ? 'reports.custom.noneYet' : 'reports.custom.noneToRun')}
              </Typography>
            ) : (
              <List dense disablePadding sx={{ maxHeight: { md: '65vh' }, overflow: 'auto' }}>
                {shown.map((r) => (
                  <ListItemButton key={r.id} selected={r.id === selectedId} onClick={() => open(r.id)}>
                    <ListItemText
                      primary={r.name}
                      secondary={r.description || undefined}
                      slotProps={{ secondary: { noWrap: true } }}
                    />
                  </ListItemButton>
                ))}
              </List>
            )}
          </Paper>
        </Grid>

        <Grid size={{ xs: 12, md: 9 }}>
          {!canWrite && selectedId == null ? (
            <Alert severity="info">{t('reports.custom.pickOne')}</Alert>
          ) : (
            <Stack spacing={1.5}>
              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
                <TextField
                  size="small"
                  label={t('reports.custom.name')}
                  value={draft.name}
                  onChange={(e) => setDraft((d) => ({ ...d, name: e.target.value }))}
                  slotProps={{ input: { readOnly: !canWrite }, htmlInput: { maxLength: 100 } }}
                  sx={{ flex: 2 }}
                />
                <SelectField
                  size="small"
                  label={t('reports.custom.database')}
                  value={draft.database}
                  onChange={(e) => setDraft((d) => ({ ...d, database: String(e.target.value) }))}
                  disabled={!canWrite}
                  sx={{ flex: 1, minWidth: 160 }}
                >
                  {data.databases.map((d) => (
                    <MenuItem key={d.key} value={d.key}>
                      {d.label}
                    </MenuItem>
                  ))}
                </SelectField>
              </Stack>
              <TextField
                size="small"
                label={t('reports.custom.description')}
                value={draft.description}
                onChange={(e) => setDraft((d) => ({ ...d, description: e.target.value }))}
                slotProps={{ input: { readOnly: !canWrite }, htmlInput: { maxLength: 1000 } }}
                multiline
                maxRows={3}
                fullWidth
              />
              {canWrite || selected ? (
                <SqlEditor
                  ref={editorRef}
                  value={draft.sql}
                  onChange={(sql) => setDraft((d) => ({ ...d, sql }))}
                  onKeyDown={onKeyDown}
                  readOnly={!canWrite}
                  minLines={canWrite ? 8 : 4}
                  ariaLabel={t('reports.custom.sql')}
                  placeholder={t(data.dialect === 'Sqlite' ? 'reports.custom.placeholderSqlite' : 'reports.custom.placeholder')}
                />
              ) : null}
              {canWrite && (
                <Typography variant="caption" color="text.secondary">
                  {t(data.dialect === 'Sqlite' ? 'reports.custom.hintSqlite' : 'reports.custom.hint')}
                </Typography>
              )}

              <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap alignItems="center">
                <Button
                  variant="contained"
                  startIcon={run.isPending ? <CircularProgress size={16} color="inherit" /> : <PlayArrowIcon />}
                  onClick={() => run.mutate()}
                  disabled={!canRun || run.isPending}
                >
                  {t('reports.custom.run')}
                </Button>
                {canWrite && (
                  <Button variant="outlined" startIcon={<SaveIcon />} onClick={() => save.mutate()} disabled={!canSave || save.isPending}>
                    {selectedId == null ? t('reports.custom.saveNew') : t('common.actions.save')}
                  </Button>
                )}
                {canWrite && (
                  <Button startIcon={<TableChartIcon />} onClick={() => setShowSchema((s) => !s)}>
                    {t('reports.custom.schema')}
                  </Button>
                )}
                <Box sx={{ flex: 1 }} />
                <SelectField
                  size="small"
                  label={t('reports.custom.orientation')}
                  value={draft.orientation}
                  onChange={(e) => setDraft((d) => ({ ...d, orientation: e.target.value as ReportOrientation }))}
                  sx={{ minWidth: 150 }}
                >
                  {ORIENTATIONS.map((o) => (
                    <MenuItem key={o} value={o}>
                      {t(`reports.custom.orientations.${o}`)}
                    </MenuItem>
                  ))}
                </SelectField>
                <Tooltip title={t('reports.custom.pdfHint')}>
                  <span>
                    <Button
                      variant="outlined"
                      startIcon={exporting === 'pdf' ? <CircularProgress size={16} /> : <PictureAsPdfIcon />}
                      onClick={() => exportAs('pdf')}
                      disabled={!canRun || exporting != null}
                    >
                      {t('reports.custom.pdf')}
                    </Button>
                  </span>
                </Tooltip>
                <Button
                  startIcon={exporting === 'csv' ? <CircularProgress size={16} /> : <DownloadIcon />}
                  onClick={() => exportAs('csv')}
                  disabled={!canRun || exporting != null}
                >
                  {t('reports.exportCsv')}
                </Button>
              </Stack>

              {showSchema && canWrite && (
                <SqlSchemaBrowser
                  tables={schema.data?.tables}
                  isLoading={schema.isLoading}
                  error={schema.error}
                  onInsert={insert}
                  hint={t('reports.custom.schemaHint')}
                  maxHeight={300}
                />
              )}

              {selected && (
                <Stack direction="row" alignItems="center" spacing={1}>
                  <Typography variant="caption" color="text.secondary" sx={{ flex: 1 }}>
                    {t('reports.custom.byline', { created: selected.createdByName || '—', updated: selected.updatedByName || '—' })}
                  </Typography>
                  {canWrite && (
                    <Button size="small" color="error" startIcon={<DeleteIcon />} onClick={() => setConfirmDelete(true)}>
                      {t('reports.custom.delete')}
                    </Button>
                  )}
                </Stack>
              )}
              {notice && (
                <Alert severity="success" onClose={() => setNotice(null)}>
                  {notice}
                </Alert>
              )}
              {error && (
                <Alert severity="error" onClose={() => setError(null)} sx={{ whiteSpace: 'pre-wrap', fontFamily: 'monospace', fontSize: 13 }}>
                  {error}
                </Alert>
              )}
              {result && <ResultTable result={result} />}
            </Stack>
          )}
        </Grid>
      </Grid>

      <Dialog open={confirmDelete} onClose={() => setConfirmDelete(false)}>
        <DialogTitle>{t('reports.custom.deleteTitle')}</DialogTitle>
        <DialogContent>
          <DialogContentText>{t('reports.custom.deleteBody', { name: selected?.name ?? '' })}</DialogContentText>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setConfirmDelete(false)}>{t('common.actions.cancel')}</Button>
          <Button
            color="error"
            variant="contained"
            onClick={() => {
              setConfirmDelete(false);
              if (selectedId != null) remove.mutate(selectedId);
            }}
          >
            {t('common.actions.delete')}
          </Button>
        </DialogActions>
      </Dialog>

      <Dialog open={pendingPick != null} onClose={() => setPendingPick(null)}>
        <DialogTitle>{t('reports.custom.unsavedTitle')}</DialogTitle>
        <DialogContent>
          <DialogContentText>{t('reports.custom.unsavedBody')}</DialogContentText>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setPendingPick(null)}>{t('common.actions.cancel')}</Button>
          <Button color="warning" variant="contained" onClick={() => pendingPick != null && open(pendingPick, true)}>
            {t('reports.custom.discard')}
          </Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}

const byName = (a: CustomReportDto, b: CustomReportDto) => a.name.localeCompare(b.name, undefined, { sensitivity: 'base' });

type Cell = string | number | boolean | null;

/** Sorts values of one column: numbers as numbers, everything else as text; empty values last either way. */
function compare(a: Cell, b: Cell): number {
  if (a == null || b == null) return a == null ? (b == null ? 0 : 1) : -1;
  if (typeof a === 'number' && typeof b === 'number') return a - b;
  return String(a).localeCompare(String(b), undefined, { numeric: true, sensitivity: 'base' });
}

/** The query's result: a banner with the row count, time and a warning when the row cap cut it short, then a
 * read-only table that scrolls sideways, sorts by a column header click and pages. */
function ResultTable({ result }: { result: CustomReportResultDto }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [sort, setSort] = useState<{ column: number; desc: boolean } | null>(null);
  const [page, setPage] = useState(0);
  const [pageSize, setPageSize] = useState(50);

  useEffect(() => {
    setSort(null);
    setPage(0);
  }, [result]);

  const rows = useMemo(() => {
    if (!sort) return result.rows;
    const sorted = [...result.rows].sort((x, y) => compare(x[sort.column], y[sort.column]));
    return sort.desc ? sorted.reverse() : sorted;
  }, [result, sort]);

  const show = (value: Cell, column: DashboardColumnDto): string => {
    if (value == null) return '—';
    if (typeof value === 'boolean') return value ? t('common.actions.yes') : t('common.actions.no');
    if (typeof value === 'number') {
      if (column.kind === 'money') return fmt.money(value);
      return Number.isInteger(value) ? fmt.number(value, { useGrouping: false }) : fmt.number(value, { maximumFractionDigits: 4 });
    }
    if (column.kind === 'date') {
      const midnight = /T00:00:00(\.0+)?$/.test(value);
      const shown = midnight ? fmt.date(value) : fmt.dateTime(value);
      return shown || value;
    }
    return value;
  };

  const numeric = (c: DashboardColumnDto) => c.kind === 'number' || c.kind === 'money';
  const pageRows = rows.slice(page * pageSize, page * pageSize + pageSize);

  return (
    <Paper variant="outlined">
      <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap sx={{ px: 1.5, py: 1 }}>
        <Typography variant="body2">
          {t('reports.custom.rows', { count: result.rows.length, formatted: fmt.number(result.rows.length) })}
        </Typography>
        <Typography variant="body2" color="text.secondary">
          · {t('reports.custom.elapsed', { ms: fmt.number(result.elapsedMs) })}
        </Typography>
        {result.truncated && (
          <Chip
            size="small"
            color="warning"
            icon={<WarningAmberIcon />}
            label={t('reports.custom.truncated', { rows: fmt.number(result.maxRows) })}
          />
        )}
      </Stack>
      {result.columns.length === 0 ? (
        <Typography variant="body2" color="text.secondary" sx={{ px: 1.5, pb: 1.5 }}>
          {t('reports.custom.noColumns')}
        </Typography>
      ) : (
        <>
          <TableContainer sx={{ maxHeight: '60vh', overflowX: 'auto' }}>
            <Table size="small" stickyHeader>
              <TableHead>
                <TableRow>
                  {result.columns.map((c, i) => (
                    <TableCell key={c.key} align={numeric(c) ? 'right' : 'left'} sx={{ whiteSpace: 'nowrap', fontWeight: 600 }}>
                      <TableSortLabel
                        active={sort?.column === i}
                        direction={sort?.column === i && sort.desc ? 'desc' : 'asc'}
                        onClick={() => {
                          setPage(0);
                          setSort((s) => (s?.column === i ? (s.desc ? null : { column: i, desc: true }) : { column: i, desc: false }));
                        }}
                      >
                        {c.key}
                      </TableSortLabel>
                    </TableCell>
                  ))}
                </TableRow>
              </TableHead>
              <TableBody>
                {pageRows.map((row, r) => (
                  <TableRow key={page * pageSize + r} hover>
                    {result.columns.map((c, i) => (
                      <TableCell
                        key={c.key}
                        align={numeric(c) ? 'right' : 'left'}
                        sx={{
                          whiteSpace: 'nowrap',
                          maxWidth: 420,
                          overflow: 'hidden',
                          textOverflow: 'ellipsis',
                          color: row[i] == null ? 'text.disabled' : undefined,
                        }}
                        title={typeof row[i] === 'string' && (row[i] as string).length > 60 ? (row[i] as string) : undefined}
                      >
                        {show(row[i], c)}
                      </TableCell>
                    ))}
                  </TableRow>
                ))}
                {rows.length === 0 && (
                  <TableRow>
                    <TableCell colSpan={result.columns.length}>
                      <Typography variant="body2" color="text.secondary">
                        {t('reports.custom.noRows')}
                      </Typography>
                    </TableCell>
                  </TableRow>
                )}
              </TableBody>
            </Table>
          </TableContainer>
          {rows.length > PAGE_SIZES[0] && (
            <TablePagination
              component="div"
              count={rows.length}
              page={page}
              onPageChange={(_, p) => setPage(p)}
              rowsPerPage={pageSize}
              onRowsPerPageChange={(e) => {
                setPageSize(Number(e.target.value));
                setPage(0);
              }}
              rowsPerPageOptions={PAGE_SIZES}
              labelRowsPerPage={t('reports.custom.rowsPerPage')}
              labelDisplayedRows={({ from, to, count }) =>
                t('reports.custom.displayedRows', { from: fmt.number(from), to: fmt.number(to), total: fmt.number(count) })
              }
            />
          )}
        </>
      )}
    </Paper>
  );
}
