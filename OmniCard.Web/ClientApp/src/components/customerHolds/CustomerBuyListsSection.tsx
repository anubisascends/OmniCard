import { useMemo, useState } from 'react';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import {
  Alert,
  Box,
  Button,
  CircularProgress,
  FormControlLabel,
  InputAdornment,
  MenuItem,
  Stack,
  Switch,
  TextField,
} from '@mui/material';
import PersonIcon from '@mui/icons-material/Person';
import SearchIcon from '@mui/icons-material/Search';
import { api } from '../../api/client';
import type { CustomerBuyListItemDto } from '../../api/types';
import { useGame } from '../../context/GameContext';
import { useSite } from '../../context/SiteContext';
import { SelectField } from '../SelectField';
import { CustomerBuyListDialog } from './CustomerBuyListDialog';
import { CustomerBuyListItemDialog, CustomerBuyListTable, InStockDialog, RemoveItemDialog } from './CustomerBuyListParts';

/**
 * Sales ▸ Customer buy lists: every card customers are looking for, by customer (or one customer's), following the
 * top bar's game and site. A customer's name opens their buy list, where cards are added.
 */
export function CustomerBuyListsSection() {
  const { t } = useTranslation();
  const { game } = useGame();
  const { siteId } = useSite();
  const [closed, setClosed] = useState(false);
  const [customerFilter, setCustomerFilter] = useState<number | 'all'>('all');
  const [search, setSearch] = useState('');
  const [openCustomer, setOpenCustomer] = useState<number | null>(null);
  const [pickCustomer, setPickCustomer] = useState<number | ''>('');
  const [editing, setEditing] = useState<CustomerBuyListItemDto | null>(null);
  const [removing, setRemoving] = useState<CustomerBuyListItemDto | null>(null);
  const [stockFor, setStockFor] = useState<CustomerBuyListItemDto | null>(null);

  const list = useQuery({
    queryKey: ['customer-buy-list', game ?? null, siteId ?? null, closed, customerFilter],
    queryFn: () =>
      api.customerBuyList({ game, siteId, closed, customerId: customerFilter === 'all' ? undefined : customerFilter }),
    placeholderData: keepPreviousData,
  });
  const customers = useQuery({ queryKey: ['customers'], queryFn: api.customers });
  const words = search.trim().toLowerCase().split(/\s+/).filter(Boolean);
  const items = useMemo(
    () =>
      (list.data?.items ?? []).filter((i) => {
        const text = `${i.customerName} ${i.name} ${i.setCode ?? ''} ${i.notes ?? ''}`.toLowerCase();
        return words.every((w) => text.includes(w));
      }),
    [list.data, words],
  );
  const withLists = new Set((customers.data ?? []).filter((c) => (c.buyListOpen ?? 0) > 0).map((c) => c.id));

  return (
    <Stack spacing={2}>
      <Stack direction={{ xs: 'column', md: 'row' }} spacing={2} alignItems={{ md: 'center' }}>
        <TextField
          size="small"
          placeholder={t('sales.customerBuyLists.search')}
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
          sx={{ minWidth: 240 }}
        />
        <SelectField
          size="small"
          label={t('sales.holds.customer')}
          value={customerFilter}
          onChange={(e) => setCustomerFilter(e.target.value === 'all' ? 'all' : Number(e.target.value))}
          sx={{ minWidth: 220 }}
        >
          <MenuItem value="all">{t('sales.customerBuyLists.allCustomers')}</MenuItem>
          {(customers.data ?? [])
            .filter((c) => withLists.has(c.id) || c.id === customerFilter)
            .map((c) => (
              <MenuItem key={c.id} value={c.id}>
                {c.name}
              </MenuItem>
            ))}
        </SelectField>
        <FormControlLabel
          control={<Switch checked={closed} onChange={(e) => setClosed(e.target.checked)} />}
          label={t('sales.customerBuyLists.closed', { count: list.data?.closedCount ?? 0 })}
        />
        <Box sx={{ flex: 1 }} />
        <Stack direction="row" spacing={1} alignItems="center">
          <SelectField
            size="small"
            label={t('sales.customerBuyLists.openFor')}
            value={pickCustomer}
            onChange={(e) => setPickCustomer(e.target.value === '' ? '' : Number(e.target.value))}
            sx={{ minWidth: 220 }}
          >
            {(customers.data ?? []).map((c) => (
              <MenuItem key={c.id} value={c.id}>
                {c.name}
              </MenuItem>
            ))}
          </SelectField>
          <Button
            variant="outlined"
            startIcon={<PersonIcon />}
            disabled={pickCustomer === ''}
            onClick={() => pickCustomer !== '' && setOpenCustomer(pickCustomer)}
          >
            {t('sales.customerBuyLists.openList')}
          </Button>
        </Stack>
      </Stack>
      {list.isError && <Alert severity="error">{(list.error as Error).message}</Alert>}
      {list.isLoading ? (
        <CircularProgress />
      ) : (
        <CustomerBuyListTable
          items={items}
          showCustomer
          onCustomer={setOpenCustomer}
          onEdit={setEditing}
          onStock={setStockFor}
          onRemove={setRemoving}
        />
      )}
      <CustomerBuyListDialog customerId={openCustomer} onClose={() => setOpenCustomer(null)} />
      <CustomerBuyListItemDialog item={editing} onClose={() => setEditing(null)} />
      <RemoveItemDialog item={removing} onClose={() => setRemoving(null)} />
      <InStockDialog item={stockFor} onClose={() => setStockFor(null)} />
    </Stack>
  );
}
