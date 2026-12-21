import { Alert, Box, Button, Chip, CircularProgress, Link, Paper, Stack, Table, TableBody, TableCell, TableHead, TableRow, Typography } from '@mui/material';
import SyncIcon from '@mui/icons-material/Sync';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { Link as RouterLink } from 'react-router-dom';
import { api } from '../../api/client';
import { useFormatters } from '../../i18n/format';
import { usePermissions } from '../../context/usePermissions';
import { payoutColor } from './ebayModel';

/**
 * Sales ▸ eBay payouts: eBay's funds right now, money from shipped orders not paid out yet, and each payout with the
 * bank reference to find it on a statement (Finances API, issue #308).
 */
export function EbayPayoutsSection() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { canAny } = usePermissions();
  const canManage = canAny('ebay.manage');
  const query = useQuery({ queryKey: ['ebay-payouts'], queryFn: () => api.ebayPayouts() });
  const sync = useMutation({
    mutationFn: () => api.ebaySyncRun(['finances']),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['ebay-payouts'] }),
  });

  if (query.isLoading) return <CircularProgress />;
  if (query.isError) return <Alert severity="error">{(query.error as Error).message}</Alert>;
  const data = query.data!;
  const funds = data.funds;

  return (
    <Stack spacing={2} alignItems="flex-start">
      <Stack direction="row" spacing={2} flexWrap="wrap" useFlexGap>
        <Figure label={t('sales.ebay.pending')} value={fmt.money(data.pendingNet)} hint={t('sales.ebay.pendingOrders', { count: data.pendingOrders })} />
        {funds && (
          <>
            <Figure label={t('sales.ebay.available')} value={fmt.money(funds.available, funds.currency)} />
            <Figure label={t('sales.ebay.processing')} value={fmt.money(funds.processing, funds.currency)} />
            <Figure label={t('sales.ebay.onHold')} value={fmt.money(funds.onHold, funds.currency)} />
            <Figure label={t('sales.ebay.totalFunds')} value={fmt.money(funds.total, funds.currency)} hint={t('sales.ebay.fundsAt', { at: fmt.dateTime(funds.at) })} />
          </>
        )}
      </Stack>
      {canManage && (
        <Button variant="outlined" startIcon={<SyncIcon />} onClick={() => sync.mutate()} disabled={sync.isPending}>
          {t('sales.ebay.syncNow')}
        </Button>
      )}
      {sync.data && Object.keys(sync.data.errors).length > 0 && (
        <Alert severity="warning">{Object.values(sync.data.errors).join(' ')}</Alert>
      )}
      {data.payouts.length === 0 ? (
        <Alert severity="info">
          {t('sales.ebay.noPayouts')}{' '}
          <Link component={RouterLink} to="/settings/ebay">
            {t('sales.ebay.settingsLink')}
          </Link>
        </Alert>
      ) : (
        <Paper variant="outlined" sx={{ alignSelf: 'stretch', overflowX: 'auto' }}>
          <Table size="small" aria-label={t('sales.ebay.payouts')}>
            <TableHead>
              <TableRow>
                <TableCell>{t('sales.ebay.date')}</TableCell>
                <TableCell>{t('sales.ebay.status')}</TableCell>
                <TableCell align="right">{t('sales.ebay.amount')}</TableCell>
                <TableCell align="right">{t('sales.ebay.transactions')}</TableCell>
                <TableCell align="right">{t('sales.ebay.orders')}</TableCell>
                <TableCell>{t('sales.ebay.bankReference')}</TableCell>
                <TableCell>{t('sales.ebay.instrument')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {data.payouts.map((p) => (
                <TableRow key={p.payoutId} hover>
                  <TableCell>{p.payoutDate ? fmt.date(p.payoutDate) : '—'}</TableCell>
                  <TableCell>
                    <Chip size="small" color={payoutColor(p.status)} label={t(`sales.ebay.payoutStatus.${p.status}`, p.status)} />
                  </TableCell>
                  <TableCell align="right">{fmt.money(p.amount, p.currency)}</TableCell>
                  <TableCell align="right">{fmt.number(p.transactionCount)}</TableCell>
                  <TableCell align="right">{fmt.number(p.orders)}</TableCell>
                  <TableCell>{p.bankReference ?? '—'}</TableCell>
                  <TableCell>{p.instrument ?? '—'}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </Paper>
      )}
    </Stack>
  );
}

function Figure({ label, value, hint }: { label: string; value: string; hint?: string }) {
  return (
    <Paper variant="outlined" sx={{ px: 2, py: 1.5, minWidth: 160 }}>
      <Typography variant="caption" color="text.secondary">
        {label}
      </Typography>
      <Typography variant="h6">{value}</Typography>
      {hint && (
        <Box>
          <Typography variant="caption" color="text.secondary">
            {hint}
          </Typography>
        </Box>
      )}
    </Paper>
  );
}
