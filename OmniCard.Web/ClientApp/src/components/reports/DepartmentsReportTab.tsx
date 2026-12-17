import { useState } from 'react';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Chip,
  LinearProgress,
  MenuItem,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  Typography,
} from '@mui/material';
import DownloadIcon from '@mui/icons-material/Download';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { DepartmentReportRowDto, DepartmentReportStatus, PaymentTender } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { SelectField } from '../SelectField';
import { useReportLabels } from './useReportLabels';

const TENDERS: PaymentTender[] = ['Cash', 'Card', 'Check', 'StoreCredit', 'GiftCard', 'RewardPoints', 'Other'];
const COLUMNS = ['transactions', 'units', 'gross', 'discounts', 'returns', 'netSales', 'tax', 'share'] as const;

/**
 * Reports ▸ Departments: sales per store department in the dates (before tax), with tax collected, units,
 * transactions and each department's share of net sales. A line counts under the department it sold under, so an
 * archived department still shows while it has sales in the dates. Payments only exist at the counter (Server).
 */
export function DepartmentsReportTab({
  from,
  to,
  siteId,
  isPersonal,
}: {
  from: string;
  to: string;
  siteId: number | undefined;
  isPersonal: boolean;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const labels = useReportLabels();
  const [status, setStatus] = useState<DepartmentReportStatus>('all');
  const [tender, setTender] = useState<PaymentTender | ''>('');
  const report = useQuery({
    queryKey: ['report-departments', from, to, siteId ?? null, status, tender],
    queryFn: () => api.reportDepartments(from, to, siteId, status, tender || undefined),
    placeholderData: keepPreviousData,
    enabled: !!from && !!to,
  });
  const rows = report.data?.rows ?? [];
  const name = (r: DepartmentReportRowDto) => r.name ?? t('reports.departments.noDepartment');

  const cell = (r: DepartmentReportRowDto, c: (typeof COLUMNS)[number]) => {
    switch (c) {
      case 'transactions':
        return fmt.number(r.transactions);
      case 'units':
        return fmt.number(r.units);
      case 'share':
        return r.share == null ? '—' : fmt.percent(r.share, 1);
      default:
        return fmt.money(r[c]);
    }
  };

  return (
    <Stack spacing={2}>
      <Stack direction="row" spacing={1.5} alignItems="center" flexWrap="wrap" useFlexGap>
        <SelectField
          size="small"
          label={t('reports.departments.status')}
          value={status}
          onChange={(e) => setStatus(e.target.value as DepartmentReportStatus)}
          sx={{ minWidth: 170 }}
        >
          {(['all', 'active', 'archived'] as const).map((s) => (
            <MenuItem key={s} value={s}>{t(`reports.departments.statuses.${s}`)}</MenuItem>
          ))}
        </SelectField>
        {!isPersonal && (
          <SelectField
            size="small"
            label={t('reports.departments.paidWith')}
            value={tender}
            onChange={(e) => setTender((e.target.value ?? '') as PaymentTender | '')}
            sx={{ minWidth: 170 }}
          >
            <MenuItem value="">{t('reports.departments.anyPayment')}</MenuItem>
            {TENDERS.map((x) => (
              <MenuItem key={x} value={x}>{labels.tender(x)}</MenuItem>
            ))}
          </SelectField>
        )}
        <Box sx={{ flex: 1 }} />
        <Button
          startIcon={<DownloadIcon />}
          component="a"
          href={api.reportDepartmentsCsvUrl(from, to, siteId, status, tender || undefined)}
          disabled={rows.length === 0}
        >
          {t('reports.exportCsv')}
        </Button>
      </Stack>
      <Typography variant="body2" color="text.secondary">{t('reports.departments.help')}</Typography>
      {report.isFetching && <LinearProgress />}
      {report.error && <Alert severity="error">{(report.error as Error).message}</Alert>}
      {report.data && rows.length === 0 && <Alert severity="info">{t('reports.departments.empty')}</Alert>}
      {rows.length > 0 && report.data && (
        <TableContainer component={Paper} variant="outlined">
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>{t('reports.departments.columns.department')}</TableCell>
                {COLUMNS.map((c) => (
                  <TableCell key={c} align="right" sx={{ whiteSpace: 'nowrap' }}>{t(`reports.departments.columns.${c}`)}</TableCell>
                ))}
              </TableRow>
            </TableHead>
            <TableBody>
              {rows.map((r) => (
                <TableRow key={r.departmentId ?? 'none'} hover>
                  <TableCell sx={{ whiteSpace: 'nowrap' }}>
                    {name(r)}
                    {!r.isActive && <Chip size="small" label={t('reports.departments.archived')} sx={{ ml: 1 }} />}
                  </TableCell>
                  {COLUMNS.map((c) => (
                    <TableCell key={c} align="right">{cell(r, c)}</TableCell>
                  ))}
                </TableRow>
              ))}
              <TableRow sx={{ '& td': { fontWeight: 600, borderTop: 2, borderColor: 'divider' } }}>
                <TableCell>{t('reports.sales.total')}</TableCell>
                {COLUMNS.map((c) => (
                  <TableCell key={c} align="right">{cell(report.data.totals, c)}</TableCell>
                ))}
              </TableRow>
            </TableBody>
          </Table>
        </TableContainer>
      )}
    </Stack>
  );
}
