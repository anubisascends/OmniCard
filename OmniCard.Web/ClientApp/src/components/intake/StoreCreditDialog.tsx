import { useEffect, useState } from 'react';
import { Link as RouterLink } from 'react-router-dom';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  CircularProgress,
  Dialog,
  DialogActions,
  Link,
  DialogContent,
  DialogTitle,
  InputAdornment,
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
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from '@mui/material';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { CustomerDto, StoreCreditType } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { usePermissions } from '../../context/usePermissions';
import { useIsPhone } from '../../lib/responsive';
import { SelectField } from '../SelectField';
import { OrderDetailDrawer } from '../dialogs/OrderDetailDrawer';

const TYPES: StoreCreditType[] = ['TradeInBuylist', 'ReturnRefund', 'ManualAdjustment', 'OrderRedemption', 'OrderVoidReversal', 'EventPrize'];
/** What credit added by hand can be for; taking it off is always an adjustment. */
const ADD_TYPES: StoreCreditType[] = ['ManualAdjustment', 'TradeInBuylist', 'ReturnRefund'];

/** A customer's store credit: the balance, the ledger a page at a time (searched, narrowed to a type; intake credits
 * link to their intake, sales open their order), and — with the Adjust store credit permission — adding or deducting
 * credit with a reason. */
export function StoreCreditDialog({ customer, onClose }: { customer: CustomerDto | null; onClose: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { can } = usePermissions();
  const isPhone = useIsPhone();
  const id = customer?.id ?? null;
  const [page, setPage] = useState(0);
  const [pageSize, setPageSize] = useState(25);
  const [typed, setTyped] = useState('');
  const [search, setSearch] = useState('');
  const [only, setOnly] = useState<StoreCreditType | ''>('');
  useEffect(() => {
    const timer = window.setTimeout(() => {
      setSearch(typed.trim());
      setPage(0);
    }, 300);
    return () => window.clearTimeout(timer);
  }, [typed]);
  const credit = useQuery({
    queryKey: ['customer-credit', id, page, pageSize, search, only],
    queryFn: () => api.customerCredit(id!, { page, pageSize, search, type: only }),
    enabled: id != null,
    // Paging keeps the rows until the next ones are in, but never another customer's.
    placeholderData: (previous, query) => (query?.queryKey[1] === id ? keepPreviousData(previous) : undefined),
  });
  const [deduct, setDeduct] = useState(false);
  const [type, setType] = useState<StoreCreditType>('ManualAdjustment');
  const [amount, setAmount] = useState('');
  const [reason, setReason] = useState('');
  // An order opened from the ledger: the dialog steps aside while its panel is open.
  const [openOrderId, setOpenOrderId] = useState<number | null>(null);

  const adjust = useMutation({
    mutationFn: () =>
      api.customerCreditAdjust(id!, {
        amount: deduct ? -Number(amount) : Number(amount),
        reason: reason.trim(),
        type: deduct ? 'ManualAdjustment' : type,
      }),
    onSuccess: () => {
      setPage(0);
      void qc.invalidateQueries({ queryKey: ['customer-credit'] });
      void qc.invalidateQueries({ queryKey: ['customers'] });
      setAmount('');
      setReason('');
    },
  });
  // The next customer starts afresh: nothing typed for this one may land on them.
  const { reset } = adjust;
  useEffect(() => {
    setPage(0);
    setTyped('');
    setSearch('');
    setOnly('');
    setDeduct(false);
    setType('ManualAdjustment');
    setAmount('');
    setReason('');
    reset();
  }, [id, reset]);
  const canApply = Number(amount) > 0 && reason.trim() !== '';
  const narrowed = search !== '' || only !== '';

  return (
    <>
      <Dialog open={customer !== null && openOrderId == null} onClose={onClose} maxWidth="md" fullWidth fullScreen={isPhone}>
        <DialogTitle>{t('sales.customers.credit.title', { name: customer?.name ?? '' })}</DialogTitle>
        <DialogContent dividers>
          {credit.isLoading && <CircularProgress />}
          {credit.isError && <Alert severity="error">{(credit.error as Error).message}</Alert>}
          {credit.data && (
            <Stack spacing={2}>
              <Box>
                <Typography variant="overline" color="text.secondary">
                  {t('sales.customers.credit.balance')}
                </Typography>
                <Typography variant="h4">{fmt.money(credit.data.balance)}</Typography>
              </Box>

              {can('sales.customers.credit') && (
                <Paper variant="outlined" sx={{ p: 2 }}>
                  <Typography variant="subtitle2">{t('sales.customers.credit.adjustTitle')}</Typography>
                  <Typography variant="caption" color="text.secondary" component="div" sx={{ mb: 1 }}>
                    {t('sales.customers.credit.adjustHelp')}
                  </Typography>
                  <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap sx={{ mb: 1.5 }}>
                    <ToggleButtonGroup
                      exclusive
                      size="small"
                      value={deduct ? 'deduct' : 'add'}
                      onChange={(_, v: 'add' | 'deduct' | null) => v && setDeduct(v === 'deduct')}
                    >
                      <ToggleButton value="add">{t('sales.customers.credit.add')}</ToggleButton>
                      <ToggleButton value="deduct">{t('sales.customers.credit.deduct')}</ToggleButton>
                    </ToggleButtonGroup>
                    {!deduct && (
                      <SelectField
                        size="small"
                        label={t('sales.customers.credit.for')}
                        value={type}
                        onChange={(e) => setType(e.target.value as StoreCreditType)}
                        sx={{ minWidth: 200 }}
                      >
                        {ADD_TYPES.map((x) => (
                          <MenuItem key={x} value={x}>
                            {t(`sales.customers.credit.types.${x}`)}
                          </MenuItem>
                        ))}
                      </SelectField>
                    )}
                  </Stack>
                  <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} alignItems={{ sm: 'flex-start' }}>
                    <TextField
                      size="small"
                      type="number"
                      label={t('sales.customers.credit.amount')}
                      value={amount}
                      onChange={(e) => setAmount(e.target.value)}
                      inputProps={{ min: 0, step: 0.01, inputMode: 'decimal' }}
                      InputProps={{ startAdornment: <InputAdornment position="start">$</InputAdornment> }}
                      sx={{ width: { sm: 160 } }}
                    />
                    <TextField
                      size="small"
                      required
                      label={t('sales.customers.credit.reason')}
                      value={reason}
                      onChange={(e) => setReason(e.target.value)}
                      inputProps={{ maxLength: 300 }}
                      sx={{ flexGrow: 1 }}
                    />
                    <Button variant="contained" disabled={!canApply || adjust.isPending} onClick={() => adjust.mutate()}>
                      {t(deduct ? 'sales.customers.credit.applyDeduct' : 'sales.customers.credit.applyAdd')}
                    </Button>
                  </Stack>
                  {adjust.isError && (
                    <Alert severity="error" sx={{ mt: 1 }}>
                      {(adjust.error as Error).message}
                    </Alert>
                  )}
                </Paper>
              )}

              <Typography variant="subtitle2">{t('sales.customers.credit.history')}</Typography>
              {(credit.data.total > 0 || narrowed) && (
                <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
                  <TextField
                    size="small"
                    label={t('sales.customers.credit.search')}
                    value={typed}
                    onChange={(e) => setTyped(e.target.value)}
                    sx={{ flexGrow: 1 }}
                  />
                  <SelectField
                    size="small"
                    label={t('sales.customers.credit.colType')}
                    value={only}
                    onChange={(e) => {
                      setOnly(e.target.value as StoreCreditType | '');
                      setPage(0);
                    }}
                    sx={{ minWidth: 200 }}
                  >
                    <MenuItem value="">{t('sales.customers.credit.allTypes')}</MenuItem>
                    {TYPES.map((x) => (
                      <MenuItem key={x} value={x}>
                        {t(`sales.customers.credit.types.${x}`)}
                      </MenuItem>
                    ))}
                  </SelectField>
                </Stack>
              )}
              {credit.data.total === 0 ? (
                <Typography variant="body2" color="text.secondary">
                  {t(narrowed ? 'sales.customers.credit.noMatch' : 'sales.customers.credit.empty')}
                </Typography>
              ) : (
                <TableContainer component={Paper} variant="outlined">
                  <Table size="small">
                    <TableHead>
                      <TableRow>
                        <TableCell>{t('sales.customers.credit.colDate')}</TableCell>
                        <TableCell>{t('sales.customers.credit.colType')}</TableCell>
                        <TableCell align="right">{t('sales.customers.credit.colAmount')}</TableCell>
                        <TableCell align="right">{t('sales.customers.credit.colBalance')}</TableCell>
                        <TableCell>{t('sales.customers.credit.colReason')}</TableCell>
                        <TableCell>{t('sales.customers.credit.colBy')}</TableCell>
                      </TableRow>
                    </TableHead>
                    <TableBody>
                      {credit.data.entries.map((e) => (
                        <TableRow key={e.id}>
                          <TableCell sx={{ whiteSpace: 'nowrap' }}>{fmt.dateTime(e.createdAt)}</TableCell>
                          <TableCell>{t(`sales.customers.credit.types.${e.type}`)}</TableCell>
                          <TableCell align="right" sx={{ color: e.amount < 0 ? 'error.main' : 'success.main' }}>
                            {fmt.money(e.amount)}
                          </TableCell>
                          <TableCell align="right">{fmt.money(e.balanceAfter)}</TableCell>
                          <TableCell>
                            {e.intakeId != null && can('intake.history') ? (
                              <RouterLink to={`/intake/history?id=${e.intakeId}`}>
                                {t('sales.customers.credit.intake', { id: e.intakeId })}
                              </RouterLink>
                            ) : e.orderId != null && can('sales.orders.view') ? (
                              <Link component="button" variant="body2" onClick={() => setOpenOrderId(e.orderId!)}>
                                {e.reason}
                              </Link>
                            ) : (
                              e.reason
                            )}
                          </TableCell>
                          <TableCell>{e.createdByName}</TableCell>
                        </TableRow>
                      ))}
                    </TableBody>
                  </Table>
                  <TablePagination
                    component="div"
                    count={credit.data.total}
                    page={page}
                    onPageChange={(_, p) => setPage(p)}
                    rowsPerPage={pageSize}
                    onRowsPerPageChange={(e) => {
                      setPageSize(Number(e.target.value));
                      setPage(0);
                    }}
                    rowsPerPageOptions={[25, 50, 100]}
                  />
                </TableContainer>
              )}
            </Stack>
          )}
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose}>{t('common.actions.close')}</Button>
        </DialogActions>
      </Dialog>
      <OrderDetailDrawer orderId={openOrderId} onClose={() => setOpenOrderId(null)} />
    </>
  );
}
