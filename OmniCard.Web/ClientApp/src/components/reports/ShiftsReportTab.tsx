import { keepPreviousData, useQuery } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  IconButton,
  LinearProgress,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  Tooltip,
  Typography,
} from '@mui/material';
import DownloadIcon from '@mui/icons-material/Download';
import ReceiptLongIcon from '@mui/icons-material/ReceiptLong';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { RegisterShiftDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { csvMoney, downloadCsv } from '../../lib/csv';

const COLS = ['opened', 'site', 'openedBy', 'closed', 'closedBy', 'sales', 'float', 'expected', 'counted', 'overShort'] as const;

/** Reports ▸ Register shifts: each shift opened in the dates, its drawer count and the Z report. */
export function ShiftsReportTab({ from, to, siteId, multiSite }: { from: string; to: string; siteId: number | undefined; multiSite: boolean }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const shifts = useQuery({
    queryKey: ['register-shifts', from, to, siteId ?? null],
    queryFn: () => api.counterShifts(from, to, siteId),
    placeholderData: keepPreviousData,
    enabled: !!from && !!to,
  });
  const rows = shifts.data ?? [];
  const cols = COLS.filter((c) => multiSite || c !== 'site');
  const money = (v: number | null) => (v == null ? '' : fmt.money(v));

  const cell = (r: RegisterShiftDto, c: (typeof COLS)[number]) => {
    switch (c) {
      case 'opened': return fmt.dateTime(r.openedAt);
      case 'site': return r.siteName;
      case 'openedBy': return r.openedByName;
      case 'closed': return r.closedAt ? fmt.dateTime(r.closedAt) : t('reports.shifts.stillOpen');
      case 'closedBy': return r.closedByName ?? '';
      case 'sales': return fmt.number(r.sales);
      case 'float': return money(r.openingFloat);
      case 'expected': return money(r.expectedCash);
      case 'counted': return money(r.countedCash);
      case 'overShort': return money(r.overShort);
    }
  };

  const exportCsv = () =>
    downloadCsv(
      `register-shifts-${from}-to-${to}.csv`,
      cols.map((c) => t(`reports.shifts.columns.${c}`)),
      rows.map((r) =>
        cols.map((c) =>
          c === 'float' ? csvMoney(r.openingFloat)
            : c === 'expected' ? (r.expectedCash == null ? '' : csvMoney(r.expectedCash))
              : c === 'counted' ? (r.countedCash == null ? '' : csvMoney(r.countedCash))
                : c === 'overShort' ? (r.overShort == null ? '' : csvMoney(r.overShort))
                  : c === 'sales' ? r.sales
                    : cell(r, c),
        ),
      ),
    );

  return (
    <Stack spacing={2}>
      <Stack direction="row" alignItems="center">
        <Typography variant="body2" color="text.secondary">{t('reports.shifts.help')}</Typography>
        <Box sx={{ flex: 1 }} />
        <Button startIcon={<DownloadIcon />} onClick={exportCsv} disabled={rows.length === 0}>
          {t('reports.exportCsv')}
        </Button>
      </Stack>
      {shifts.isFetching && <LinearProgress />}
      {shifts.error && <Alert severity="error">{(shifts.error as Error).message}</Alert>}
      {shifts.data && rows.length === 0 && <Alert severity="info">{t('reports.shifts.empty')}</Alert>}
      {rows.length > 0 && (
        <TableContainer component={Paper} variant="outlined">
          <Table size="small">
            <TableHead>
              <TableRow>
                {cols.map((c) => (
                  <TableCell key={c} align={['sales', 'float', 'expected', 'counted', 'overShort'].includes(c) ? 'right' : 'left'}>
                    {t(`reports.shifts.columns.${c}`)}
                  </TableCell>
                ))}
                <TableCell />
              </TableRow>
            </TableHead>
            <TableBody>
              {rows.map((r) => (
                <TableRow key={r.id} hover>
                  {cols.map((c) => (
                    <TableCell
                      key={c}
                      align={['sales', 'float', 'expected', 'counted', 'overShort'].includes(c) ? 'right' : 'left'}
                      sx={c === 'overShort' && r.overShort ? { color: r.overShort < 0 ? 'error.main' : 'warning.main', fontWeight: 600 } : undefined}
                    >
                      {cell(r, c)}
                    </TableCell>
                  ))}
                  <TableCell padding="checkbox">
                    <Tooltip title={r.closedAt ? t('reports.shifts.zReport') : t('reports.shifts.xReport')}>
                      <IconButton size="small" component="a" href={api.counterShiftReportUrl(r.id)} target="_blank" rel="noopener">
                        <ReceiptLongIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}
    </Stack>
  );
}
