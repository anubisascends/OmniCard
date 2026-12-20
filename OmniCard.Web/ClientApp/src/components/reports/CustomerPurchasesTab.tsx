import { useEffect, useState } from 'react';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Chip,
  IconButton,
  InputAdornment,
  LinearProgress,
  Link,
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
import PersonSearchIcon from '@mui/icons-material/PersonSearch';
import SearchIcon from '@mui/icons-material/Search';
import FilterAltIcon from '@mui/icons-material/FilterAlt';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type {
  CustomerPurchaseQuery,
  CustomerPurchaseRowDto,
  CustomerPurchaseSort,
  CustomerPurchaseStatus,
} from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { languageName } from '../../lib/languageName';
import { usePermissions } from '../../context/usePermissions';
import { SelectField } from '../SelectField';
import { OrderDetailDrawer } from '../dialogs/OrderDetailDrawer';
import { useReportLabels } from './useReportLabels';

const STATUSES: CustomerPurchaseStatus[] = ['active', 'sold', 'open', 'cancelled', 'all'];
const PAGE_SIZES = [25, 50, 100, 200];
/** Columns in table order; the sortable ones carry their server sort key. */
const COLUMNS: { key: string; sort?: CustomerPurchaseSort; right?: boolean }[] = [
  { key: 'date', sort: 'date' },
  { key: 'customer', sort: 'customer' },
  { key: 'product', sort: 'product' },
  { key: 'quantity', sort: 'quantity', right: true },
  { key: 'unitPrice', sort: 'price', right: true },
  { key: 'total', sort: 'total', right: true },
  { key: 'order', sort: 'order' },
  { key: 'site' },
];
/** Sorts that start newest / largest first, like the server's defaults. */
const DESC_FIRST = new Set<CustomerPurchaseSort>(['date', 'quantity', 'price', 'total', 'order']);

/** What's typed, sent once typing pauses so each key doesn't run a search. */
function useDebounced(value: string, ms = 300) {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const id = setTimeout(() => setDebounced(value), ms);
    return () => clearTimeout(id);
  }, [value, ms]);
  return debounced;
}

/** Reports ▸ Customer purchases: who bought what, one row per order line, searched by customer and/or product. A
 * customer's name pins the search to them (their whole history); a product's name searches for it (everyone who bought
 * it). Totals cover every matching row, not just the page. On screen only. */
export function CustomerPurchasesTab({ siteId, multiSite }: { siteId: number | undefined; multiSite: boolean }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const labels = useReportLabels();
  const { can } = usePermissions();
  const canOpenOrder = can('sales.orders.view');

  const [customerText, setCustomerText] = useState('');
  const [productText, setProductText] = useState('');
  const [pinned, setPinned] = useState<{ id: number; name: string } | null>(null);
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const [status, setStatus] = useState<CustomerPurchaseStatus>('active');
  const [sort, setSort] = useState<{ key: CustomerPurchaseSort; desc: boolean }>({ key: 'date', desc: true });
  const [page, setPage] = useState(0);
  const [pageSize, setPageSize] = useState(50);
  const [orderId, setOrderId] = useState<number | null>(null);

  const customer = useDebounced(customerText.trim());
  const product = useDebounced(productText.trim());
  const validRange = !from || !to || from <= to;

  // A new search starts on its first page.
  useEffect(() => setPage(0), [customer, product, pinned, from, to, status, siteId]);

  const query: CustomerPurchaseQuery = {
    customer: customer || undefined,
    customerId: pinned?.id,
    product: product || undefined,
    from: from || undefined,
    to: to || undefined,
    status,
    siteId,
    page,
    pageSize,
    sort: sort.key,
    dir: sort.desc ? 'desc' : 'asc',
  };
  const report = useQuery({
    queryKey: ['report-customer-purchases', query],
    queryFn: () => api.reportCustomerPurchases(query),
    placeholderData: keepPreviousData,
    enabled: validRange,
  });
  const data = report.data;
  const rows = data?.rows ?? [];
  const summary = data?.summary;
  const filtered = !!(customer || product || pinned || from || to || status !== 'active');
  const cols = COLUMNS.filter((c) => multiSite || c.key !== 'site');

  const pinCustomer = (row: CustomerPurchaseRowDto) => {
    setPinned({ id: row.customerId, name: row.customerName ?? `#${row.customerId}` });
    setCustomerText('');
  };
  const searchProduct = (name: string) => {
    setProductText(name);
    setPinned(null);
    setCustomerText('');
  };
  const clearAll = () => {
    setCustomerText('');
    setProductText('');
    setPinned(null);
    setFrom('');
    setTo('');
    setStatus('active');
  };
  const sortBy = (key: CustomerPurchaseSort) => {
    setPage(0);
    setSort((s) => (s.key === key ? { key, desc: !s.desc } : { key, desc: DESC_FIRST.has(key) }));
  };

  const customerLabel = (row: CustomerPurchaseRowDto) =>
    row.isWalkIn ? t('reports.customerPurchases.walkIn') : (row.customerName ?? t('reports.customerPurchases.unknownCustomer'));
  const productDetails = (row: CustomerPurchaseRowDto) =>
    [
      row.setName,
      row.condition,
      row.foil ? (row.foilType ?? t('common.labels.foil')) : null,
      row.language && row.language !== 'en' ? languageName(t, row.language) : null,
    ]
      .filter(Boolean)
      .join(' · ');

  return (
    <Stack spacing={2}>
      <Typography variant="body2" color="text.secondary">
        {t('reports.customerPurchases.help')}
      </Typography>

      <Stack direction="row" spacing={1.5} flexWrap="wrap" useFlexGap alignItems="center">
        {pinned ? (
          <Chip
            icon={<PersonSearchIcon />}
            label={t('reports.customerPurchases.pinned', { name: pinned.name })}
            onDelete={() => setPinned(null)}
            color="primary"
            variant="outlined"
            sx={{ height: 40 }}
          />
        ) : (
          <TextField
            size="small"
            label={t('reports.customerPurchases.customer')}
            placeholder={t('reports.customerPurchases.customerPlaceholder')}
            value={customerText}
            onChange={(e) => setCustomerText(e.target.value)}
            sx={{ minWidth: 240 }}
            slotProps={{
              input: {
                startAdornment: (
                  <InputAdornment position="start">
                    <PersonSearchIcon fontSize="small" />
                  </InputAdornment>
                ),
              },
            }}
          />
        )}
        <TextField
          size="small"
          label={t('reports.customerPurchases.product')}
          placeholder={t('reports.customerPurchases.productPlaceholder')}
          value={productText}
          onChange={(e) => setProductText(e.target.value)}
          sx={{ minWidth: 240 }}
          slotProps={{
            input: {
              startAdornment: (
                <InputAdornment position="start">
                  <SearchIcon fontSize="small" />
                </InputAdornment>
              ),
            },
          }}
        />
        <TextField
          size="small"
          type="date"
          label={t('reports.range.from')}
          value={from}
          onChange={(e) => setFrom(e.target.value)}
          slotProps={{ inputLabel: { shrink: true } }}
          error={!validRange}
        />
        <TextField
          size="small"
          type="date"
          label={t('reports.range.to')}
          value={to}
          onChange={(e) => setTo(e.target.value)}
          slotProps={{ inputLabel: { shrink: true } }}
          error={!validRange}
        />
        <SelectField
          size="small"
          label={t('reports.customerPurchases.status')}
          value={status}
          onChange={(e) => setStatus(e.target.value as CustomerPurchaseStatus)}
          sx={{ minWidth: 190 }}
        >
          {STATUSES.map((s) => (
            <MenuItem key={s} value={s}>
              {t(`reports.customerPurchases.statuses.${s}`)}
            </MenuItem>
          ))}
        </SelectField>
        {filtered && <Button onClick={clearAll}>{t('common.actions.clear')}</Button>}
      </Stack>

      {summary && (
        <Stack direction="row" spacing={3} flexWrap="wrap" useFlexGap>
          {(
            [
              ['lines', fmt.number(summary.lines)],
              ['orders', fmt.number(summary.orders)],
              ['customers', fmt.number(summary.customers)],
              ['quantity', fmt.number(summary.quantity)],
              ['returned', fmt.number(summary.returned)],
              ['total', fmt.money(summary.total)],
            ] as const
          ).map(([key, value]) => (
            <Box key={key}>
              <Typography variant="caption" color="text.secondary">
                {t(`reports.customerPurchases.summary.${key}`)}
              </Typography>
              <Typography variant="h6">{value}</Typography>
            </Box>
          ))}
        </Stack>
      )}

      {report.isFetching && <LinearProgress />}
      {report.error && <Alert severity="error">{(report.error as Error).message}</Alert>}
      {data && rows.length === 0 && (
        <Alert severity="info">{t(filtered ? 'reports.customerPurchases.noMatches' : 'reports.customerPurchases.empty')}</Alert>
      )}

      {rows.length > 0 && (
        <Paper variant="outlined">
          <TableContainer sx={{ overflowX: 'auto' }}>
            <Table size="small">
              <TableHead>
                <TableRow>
                  {cols.map((c) => (
                    <TableCell key={c.key} align={c.right ? 'right' : 'left'} sx={{ whiteSpace: 'nowrap' }}>
                      {c.sort ? (
                        <TableSortLabel
                          active={sort.key === c.sort}
                          direction={sort.key === c.sort && sort.desc ? 'desc' : 'asc'}
                          onClick={() => sortBy(c.sort!)}
                        >
                          {t(`reports.customerPurchases.columns.${c.key}`)}
                        </TableSortLabel>
                      ) : (
                        t(`reports.customerPurchases.columns.${c.key}`)
                      )}
                    </TableCell>
                  ))}
                </TableRow>
              </TableHead>
              <TableBody>
                {rows.map((row) => {
                  const details = productDetails(row);
                  const crossedOut = row.status === 'Cancelled' || row.voided;
                  return (
                    <TableRow key={row.lineId ?? `order-${row.orderId}`} hover>
                      <TableCell sx={{ whiteSpace: 'nowrap' }}>{fmt.dateTime(row.orderDate)}</TableCell>
                      <TableCell>
                        <Tooltip title={t('reports.customerPurchases.showCustomer')}>
                          <Link component="button" type="button" underline="hover" onClick={() => pinCustomer(row)} sx={{ textAlign: 'left' }}>
                            {customerLabel(row)}
                          </Link>
                        </Tooltip>
                        {row.customerEmail && !row.isWalkIn && (
                          <Typography variant="caption" color="text.secondary" component="div">
                            {row.customerEmail}
                          </Typography>
                        )}
                      </TableCell>
                      <TableCell>
                        {row.productName ? (
                          <Stack direction="row" spacing={0.5} alignItems="center">
                            <Typography variant="body2" sx={{ textDecoration: crossedOut ? 'line-through' : undefined }}>
                              {row.productName}
                            </Typography>
                            <Tooltip title={t('reports.customerPurchases.showProduct')}>
                              <IconButton
                                size="small"
                                aria-label={t('reports.customerPurchases.showProduct')}
                                onClick={() => searchProduct(row.productName!)}
                              >
                                <FilterAltIcon fontSize="inherit" />
                              </IconButton>
                            </Tooltip>
                            {row.kind !== 'Single' && (
                              <Chip size="small" variant="outlined" label={t(`reports.customerPurchases.kinds.${row.kind}`)} />
                            )}
                          </Stack>
                        ) : (
                          <Typography variant="body2" color="text.secondary">
                            {t(`reports.customerPurchases.kinds.${row.kind}`)}
                          </Typography>
                        )}
                        {details && (
                          <Typography variant="caption" color="text.secondary" component="div">
                            {details}
                          </Typography>
                        )}
                      </TableCell>
                      <TableCell align="right" sx={{ whiteSpace: 'nowrap' }}>
                        {fmt.number(row.quantity)}
                        {row.returnedQuantity > 0 && (
                          <Typography variant="caption" color="warning.main" component="div">
                            {t('reports.customerPurchases.returned', { count: row.returnedQuantity, value: fmt.number(row.returnedQuantity) })}
                          </Typography>
                        )}
                      </TableCell>
                      <TableCell align="right">{row.lineId == null ? '' : fmt.money(row.unitPrice)}</TableCell>
                      <TableCell align="right">{fmt.money(row.lineTotal)}</TableCell>
                      <TableCell sx={{ whiteSpace: 'nowrap' }}>
                        {canOpenOrder ? (
                          <Link component="button" type="button" underline="hover" onClick={() => setOrderId(row.orderId)}>
                            {row.orderNumber || `#${row.orderId}`}
                          </Link>
                        ) : (
                          <span>{row.orderNumber || `#${row.orderId}`}</span>
                        )}
                        <Stack direction="row" spacing={0.5} sx={{ mt: 0.25 }}>
                          <Chip size="small" variant="outlined" label={labels.channel(row.channel)} />
                          {row.voided ? (
                            <Chip size="small" color="error" label={t('reports.customerPurchases.voided')} />
                          ) : (
                            <Chip
                              size="small"
                              color={row.status === 'Cancelled' ? 'error' : row.status === 'Completed' || row.status === 'Shipped' ? 'success' : 'default'}
                              variant={row.status === 'Cancelled' ? 'filled' : 'outlined'}
                              label={
                                row.isPreOrder && row.status === 'Created'
                                  ? t('reports.customerPurchases.preOrder')
                                  : t(`reports.customerPurchases.orderStatuses.${row.status}`, { defaultValue: row.status })
                              }
                            />
                          )}
                        </Stack>
                      </TableCell>
                      {multiSite && <TableCell>{row.siteName}</TableCell>}
                    </TableRow>
                  );
                })}
              </TableBody>
            </Table>
          </TableContainer>
          <TablePagination
            component="div"
            count={summary?.lines ?? 0}
            page={page}
            onPageChange={(_, p) => setPage(p)}
            rowsPerPage={pageSize}
            onRowsPerPageChange={(e) => {
              setPageSize(Number(e.target.value));
              setPage(0);
            }}
            rowsPerPageOptions={PAGE_SIZES}
            labelRowsPerPage={t('reports.custom.rowsPerPage')}
            labelDisplayedRows={({ from: first, to: last, count }) =>
              t('reports.custom.displayedRows', { from: fmt.number(first), to: fmt.number(last), total: fmt.number(count) })
            }
          />
        </Paper>
      )}

      <OrderDetailDrawer orderId={orderId} onClose={() => setOrderId(null)} />
    </Stack>
  );
}
