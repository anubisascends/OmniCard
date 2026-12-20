import { useMemo, useState } from 'react';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import {
  Alert,
  Box,
  Button,
  Chip,
  CircularProgress,
  FormControlLabel,
  InputAdornment,
  Paper,
  Snackbar,
  Stack,
  Switch,
  TextField,
  Typography,
} from '@mui/material';
import SearchIcon from '@mui/icons-material/Search';
import { Link as RouterLink } from 'react-router-dom';
import { api } from '../../api/client';
import type { CustomerHoldActionResultDto, CustomerHoldDto } from '../../api/types';
import { useSite } from '../../context/SiteContext';
import { groupByCustomer } from '../../lib/customerHolds';
import { OrderDetailDrawer } from '../dialogs/OrderDetailDrawer';
import { useNow } from './holdBits';
import { CustomerBuyListDialog } from './CustomerBuyListDialog';
import { CustomerGroup, HistoryTable } from './HoldTables';

const matches = (h: CustomerHoldDto, words: string[]) => {
  const text = [h.customerName, h.customerEmail, h.customerPhone, h.name, h.setCode, h.locationName]
    .filter(Boolean)
    .join(' ')
    .toLowerCase();
  return words.every((w) => text.includes(w));
};

/**
 * Sales ▸ Customer holds: copies held for customers who asked for them, grouped by customer with their contact
 * details, how long each hold has left, and the actions (confirm, contact, extend, fulfill, release). Customers
 * with flagged or expired holds come first. Follows the top bar's site.
 */
export function HoldsQueue() {
  const { t } = useTranslation();
  const { siteId, multiSite } = useSite();
  const [history, setHistory] = useState(false);
  const [search, setSearch] = useState('');
  const [orderId, setOrderId] = useState<number | null>(null);
  const [made, setMade] = useState<number[]>([]);
  const [customerId, setCustomerId] = useState<number | null>(null);
  const now = useNow();

  const holds = useQuery({
    queryKey: ['customer-holds', siteId ?? null, history],
    queryFn: () => api.customerHolds({ siteId, history }),
    placeholderData: keepPreviousData,
    refetchInterval: 60_000,
  });

  const words = search.trim().toLowerCase().split(/\s+/).filter(Boolean);
  const shown = useMemo(() => (holds.data ?? []).filter((h) => matches(h, words)), [holds.data, words]);
  const groups = useMemo(() => groupByCustomer(shown), [shown]);
  const pending = shown.filter((h) => h.status === 'PendingHold').length;
  const expired = shown.filter((h) => h.expired).length;

  const onDone = (r: CustomerHoldActionResultDto) => {
    if (r.orderIds.length > 0) setMade(r.orderIds);
  };

  return (
    <Stack spacing={2}>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} alignItems={{ sm: 'center' }}>
        <TextField
          size="small"
          placeholder={t('sales.holds.search')}
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          slotProps={{
            input: {
              startAdornment: (
                <InputAdornment position="start">
                  <SearchIcon fontSize="small" />
                </InputAdornment>
              ),
            },
          }}
          sx={{ minWidth: 280 }}
        />
        <FormControlLabel
          control={<Switch checked={history} onChange={(e) => setHistory(e.target.checked)} />}
          label={t('sales.holds.showHistory')}
        />
        {!history && (
          <Stack direction="row" spacing={1}>
            {pending > 0 && <Chip color="info" label={t('sales.holds.pendingCount', { count: pending })} />}
            {expired > 0 && <Chip color="error" label={t('sales.holds.expiredCount', { count: expired })} />}
          </Stack>
        )}
        <Box sx={{ flex: 1 }} />
        <Button component={RouterLink} to="/sales/customer-buy-lists">
          {t('sales.holds.openBuyLists')}
        </Button>
      </Stack>
      {holds.isError && <Alert severity="error">{(holds.error as Error).message}</Alert>}
      {holds.isLoading ? (
        <CircularProgress />
      ) : history ? (
        <HistoryTable holds={shown} withSite={multiSite && siteId == null} onOrder={setOrderId} />
      ) : groups.length === 0 ? (
        <Paper variant="outlined" sx={{ p: 3 }}>
          <Typography color="text.secondary">{t('sales.holds.empty')}</Typography>
        </Paper>
      ) : (
        groups.map((g) => (
          <CustomerGroup
            key={g.customerId}
            group={g}
            now={now}
            withSite={multiSite && siteId == null}
            onDone={onDone}
            onOpenCustomer={() => setCustomerId(g.customerId)}
          />
        ))
      )}
      <Snackbar
        open={made.length > 0}
        autoHideDuration={8000}
        onClose={() => setMade([])}
        message={t('sales.holds.fulfill.ordersMade', { count: made.length })}
        action={
          <Button
            color="secondary"
            size="small"
            onClick={() => {
              setOrderId(made[0]);
              setMade([]);
            }}
          >
            {t('common.actions.open')}
          </Button>
        }
      />
      <OrderDetailDrawer orderId={orderId} onClose={() => setOrderId(null)} />
      <CustomerBuyListDialog customerId={customerId} onClose={() => setCustomerId(null)} />
    </Stack>
  );
}
