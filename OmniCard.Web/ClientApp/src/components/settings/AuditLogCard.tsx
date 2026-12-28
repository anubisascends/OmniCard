import { Fragment, useState } from 'react';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Chip,
  CircularProgress,
  IconButton,
  MenuItem,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TablePagination,
  TableRow,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import DownloadIcon from '@mui/icons-material/Download';
import ExpandMoreIcon from '@mui/icons-material/ExpandMore';
import ExpandLessIcon from '@mui/icons-material/ExpandLess';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { AuditEventDto, AuditQuery } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { useSite } from '../../context/SiteContext';
import { SelectField } from '../SelectField';
import { dayString } from '../reports/reportDates';

const KIND_COLORS: Record<string, 'default' | 'warning' | 'error' | 'info' | 'success'> = {
  PriceOverride: 'info',
  Discount: 'info',
  Void: 'error',
  Refund: 'warning',
  StoreCreditAdjust: 'warning',
  GiftCardAdjust: 'warning',
  RegisterClose: 'success',
  CashMovement: 'default',
  Reprice: 'default',
  PinLockout: 'error',
  PinCleared: 'default',
  RegisterEnrolled: 'default',
  RegisterRevoked: 'default',
  KioskPin: 'info',
  KioskAddress: 'default',
  KioskSignUp: 'info',
  Event: 'warning',
};

/**
 * Settings ▸ Audit log: what staff did that the owner may want to check — prices changed at the counter, discounts
 * given on a manager's approval or over the limit, voids, refunds, store-credit and gift-card adjustments, register
 * counts, cash in and out, reprices, PIN lockouts and registers. Follows the top-bar site; newest first.
 */
export function AuditLogCard() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { siteId } = useSite();
  const [from, setFrom] = useState(() => {
    const d = new Date();
    d.setDate(d.getDate() - 6);
    return dayString(d);
  });
  const [to, setTo] = useState(() => dayString(new Date()));
  const [kind, setKind] = useState('');
  const [userId, setUserId] = useState<number | ''>('');
  const [orderId, setOrderId] = useState('');
  const [text, setText] = useState('');
  const [page, setPage] = useState(0);
  const [pageSize, setPageSize] = useState(50);
  const [open, setOpen] = useState<number | null>(null);

  const query: AuditQuery = {
    from: from || undefined,
    to: to || undefined,
    kind: kind || undefined,
    userId: userId === '' ? undefined : userId,
    orderId: Number(orderId) > 0 ? Number(orderId) : undefined,
    siteId,
    q: text.trim() || undefined,
  };
  const filters = useQuery({ queryKey: ['audit-filters'], queryFn: api.auditFilters });
  const log = useQuery({
    queryKey: ['audit', query, page, pageSize],
    queryFn: () => api.auditLog({ ...query, page: page + 1, pageSize }),
    placeholderData: keepPreviousData,
  });
  const reset = () => setPage(0);
  const kindName = (k: string) => t(`staff.audit.kinds.${k}`, { defaultValue: k });

  return (
    <Paper variant="outlined" sx={{ p: 2 }}>
      <Stack direction="row" alignItems="center" justifyContent="space-between" sx={{ mb: 1 }}>
        <Typography variant="h6">{t('staff.audit.title')}</Typography>
        <Button startIcon={<DownloadIcon />} component="a" href={api.auditCsvUrl(query)}>
          {t('staff.audit.csv')}
        </Button>
      </Stack>
      <Typography variant="body2" color="text.secondary" gutterBottom>
        {t('staff.audit.description')}
      </Typography>

      <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap sx={{ my: 2 }}>
        <TextField
          size="small"
          type="date"
          label={t('staff.audit.from')}
          value={from}
          onChange={(e) => {
            setFrom(e.target.value);
            reset();
          }}
          slotProps={{ inputLabel: { shrink: true } }}
        />
        <TextField
          size="small"
          type="date"
          label={t('staff.audit.to')}
          value={to}
          onChange={(e) => {
            setTo(e.target.value);
            reset();
          }}
          slotProps={{ inputLabel: { shrink: true } }}
        />
        <SelectField
          size="small"
          label={t('staff.audit.kind')}
          value={kind}
          onChange={(e) => {
            setKind(String(e.target.value));
            reset();
          }}
          sx={{ minWidth: 200 }}
        >
          <MenuItem value="">{t('staff.audit.allKinds')}</MenuItem>
          {(filters.data?.kinds ?? []).map((k) => (
            <MenuItem key={k} value={k}>
              {kindName(k)}
            </MenuItem>
          ))}
        </SelectField>
        <SelectField
          size="small"
          label={t('staff.audit.person')}
          value={userId}
          onChange={(e) => {
            setUserId(e.target.value === '' ? '' : Number(e.target.value));
            reset();
          }}
          sx={{ minWidth: 180 }}
        >
          <MenuItem value="">{t('staff.audit.everyone')}</MenuItem>
          {(filters.data?.people ?? []).map((p) => (
            <MenuItem key={p.id} value={p.id}>
              {p.name}
            </MenuItem>
          ))}
        </SelectField>
        <TextField
          size="small"
          label={t('staff.audit.order')}
          value={orderId}
          onChange={(e) => {
            setOrderId(e.target.value.replace(/\D/g, ''));
            reset();
          }}
          sx={{ width: 110 }}
          slotProps={{ htmlInput: { inputMode: 'numeric' } }}
        />
        <TextField
          size="small"
          label={t('staff.audit.search')}
          value={text}
          onChange={(e) => {
            setText(e.target.value);
            reset();
          }}
          sx={{ minWidth: 200, flexGrow: 1 }}
        />
      </Stack>

      {log.error && <Alert severity="error">{(log.error as Error).message}</Alert>}
      {log.isLoading ? (
        <CircularProgress size={24} />
      ) : (log.data?.items.length ?? 0) === 0 ? (
        <Typography color="text.secondary" sx={{ py: 2 }}>
          {t('staff.audit.empty')}
        </Typography>
      ) : (
        <Box sx={{ overflowX: 'auto' }}>
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>{t('staff.audit.colWhen')}</TableCell>
                <TableCell>{t('staff.audit.colWhat')}</TableCell>
                <TableCell>{t('staff.audit.colWho')}</TableCell>
                <TableCell>{t('staff.audit.colDetail')}</TableCell>
                <TableCell align="right">{t('staff.audit.colAmount')}</TableCell>
                <TableCell padding="checkbox" />
              </TableRow>
            </TableHead>
            <TableBody>
              {log.data!.items.map((e) => (
                <Fragment key={e.id}>
                  <TableRow hover>
                    <TableCell sx={{ whiteSpace: 'nowrap' }}>{fmt.dateTime(e.at)}</TableCell>
                    <TableCell>
                      <Chip size="small" color={KIND_COLORS[e.kind] ?? 'default'} label={kindName(e.kind)} />
                    </TableCell>
                    <TableCell>
                      {e.userName || '—'}
                      {e.approvedByName && (
                        <Typography variant="caption" color="text.secondary" component="div">
                          {t('staff.audit.approvedBy', { name: e.approvedByName })}
                        </Typography>
                      )}
                    </TableCell>
                    <TableCell>
                      <Typography variant="body2">{e.summary}</Typography>
                      <Meta event={e} />
                    </TableCell>
                    <TableCell align="right" sx={{ whiteSpace: 'nowrap' }}>
                      {e.amount != null ? fmt.money(e.amount) : ''}
                    </TableCell>
                    <TableCell padding="checkbox">
                      {e.details && (
                        <Tooltip title={t('staff.audit.details')}>
                          <IconButton size="small" onClick={() => setOpen(open === e.id ? null : e.id)}>
                            {open === e.id ? <ExpandLessIcon fontSize="small" /> : <ExpandMoreIcon fontSize="small" />}
                          </IconButton>
                        </Tooltip>
                      )}
                    </TableCell>
                  </TableRow>
                  {open === e.id && e.details && (
                    <TableRow>
                      <TableCell colSpan={6}>
                        <Box
                          component="pre"
                          sx={{ m: 0, fontSize: 12, whiteSpace: 'pre-wrap', wordBreak: 'break-word', color: 'text.secondary' }}
                        >
                          {pretty(e.details)}
                        </Box>
                      </TableCell>
                    </TableRow>
                  )}
                </Fragment>
              ))}
            </TableBody>
          </Table>
          <TablePagination
            component="div"
            count={log.data!.total}
            page={page}
            onPageChange={(_, p) => setPage(p)}
            rowsPerPage={pageSize}
            onRowsPerPageChange={(e) => {
              setPageSize(Number(e.target.value));
              setPage(0);
            }}
            rowsPerPageOptions={[25, 50, 100, 200]}
          />
        </Box>
      )}
    </Paper>
  );
}

/** Where it happened and why: site, order, customer and the reason given. */
function Meta({ event }: { event: AuditEventDto }) {
  const { t } = useTranslation();
  const parts = [
    event.siteName,
    event.orderId != null ? t('staff.audit.orderRef', { id: event.orderId }) : null,
    event.customerName,
    event.reason ? t('staff.audit.reason', { reason: event.reason }) : null,
  ].filter(Boolean);
  if (parts.length === 0) return null;
  return (
    <Typography variant="caption" color="text.secondary">
      {parts.join(' · ')}
    </Typography>
  );
}

function pretty(json: string): string {
  try {
    return JSON.stringify(JSON.parse(json), null, 2);
  } catch {
    return json;
  }
}
