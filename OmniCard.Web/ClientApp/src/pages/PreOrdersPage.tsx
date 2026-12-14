import { useMemo, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  CircularProgress,
  MenuItem,
  Stack,
  Tab,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Tabs,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import InventoryIcon from '@mui/icons-material/Inventory2';
import CheckIcon from '@mui/icons-material/Check';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import { usePermissions } from '../context/usePermissions';
import { useSite } from '../context/SiteContext';
import { useFormatters } from '../i18n/format';
import { SelectField } from '../components/SelectField';
import { BookPreOrderDialog } from '../components/preorders/BookPreOrderDialog';
import { PreOrderDrawer } from '../components/preorders/PreOrderDrawer';
import { PreOrderStatusChip, useAllocationText, useGameName } from '../components/preorders/PreOrderParts';
import { dayOnly } from '../components/purchasing/SupplierDialog';

type PreOrderTab = 'list' | 'products';
const FILTERS = ['open', 'ready', 'waiting', 'closed', 'all'] as const;
type Filter = (typeof FILTERS)[number];

/** Sales ▸ Pre-orders: customers' reservations of sealed product, booked here and picked up at the counter. */
export function PreOrdersPage() {
  const { t } = useTranslation();
  const [params, setParams] = useSearchParams();
  const tab: PreOrderTab = params.get('tab') === 'products' ? 'products' : 'list';
  const opened = Number(params.get('id')) || null;
  const setOpened = (id: number | null) =>
    setParams(
      (p) => {
        const next = new URLSearchParams(p);
        if (id == null) next.delete('id');
        else next.set('id', String(id));
        return next;
      },
      { replace: true },
    );

  return (
    <Box>
      <Typography variant="h4" gutterBottom>
        {t('preorders.title')}
      </Typography>
      <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
        {t('preorders.intro')}
      </Typography>
      <Tabs
        value={tab}
        onChange={(_, v: PreOrderTab) => setParams(v === 'list' ? {} : { tab: v }, { replace: true })}
        sx={{ mb: 2, borderBottom: 1, borderColor: 'divider' }}
        variant="scrollable"
        allowScrollButtonsMobile
      >
        <Tab value="list" label={t('preorders.tabs.list')} />
        <Tab value="products" label={t('preorders.tabs.products')} />
      </Tabs>
      {tab === 'list' ? <ListTab onOpen={setOpened} /> : <ProductsTab />}
      <PreOrderDrawer preOrderId={opened} onClose={() => setOpened(null)} />
    </Box>
  );
}

function ListTab({ onOpen }: { onOpen: (id: number) => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { can } = usePermissions();
  const manage = can('sales.preorders.manage');
  const { siteId, sites, multiSite } = useSite();
  // One site: book there. Several: the top bar's pick.
  const bookingSite = multiSite ? sites.find((s) => s.id === siteId) : sites[0];
  const [filter, setFilter] = useState<Filter>('open');
  const [search, setSearch] = useState('');
  const [bookOpen, setBookOpen] = useState(false);
  const [message, setMessage] = useState<{ severity: 'success' | 'info' | 'warning'; text: string } | null>(null);
  const allocationText = useAllocationText();

  const list = useQuery({
    queryKey: ['preorders', siteId ?? null, filter],
    queryFn: () => api.preOrders(siteId, filter),
  });
  const allocate = useMutation({
    mutationFn: () => api.preOrderAllocate(siteId),
    onSuccess: (res) => {
      setMessage({ severity: res.length ? 'success' : 'info', text: allocationText(res) });
      void qc.invalidateQueries({ queryKey: ['preorders'] });
      void qc.invalidateQueries({ queryKey: ['preorder'] });
      void qc.invalidateQueries({ queryKey: ['preorder-products'] });
    },
    onError: (e) => setMessage({ severity: 'warning', text: (e as Error).message }),
  });

  const rows = useMemo(() => {
    const words = search.trim().toLowerCase().split(/\s+/).filter(Boolean);
    if (!words.length) return list.data ?? [];
    return (list.data ?? []).filter((r) => {
      const text = `${r.id} ${r.customerName} ${r.customerPhone ?? ''} ${r.customerEmail ?? ''} ${r.items} ${r.notes ?? ''}`.toLowerCase();
      return words.every((w) => text.includes(w));
    });
  }, [list.data, search]);

  return (
    <Box>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ mb: 2 }} alignItems={{ sm: 'center' }}>
        <SelectField
          size="small"
          label={t('preorders.filter.label')}
          value={filter}
          onChange={(e) => setFilter(e.target.value as Filter)}
          sx={{ minWidth: 200 }}
        >
          {FILTERS.map((f) => (
            <MenuItem key={f} value={f}>
              {t(`preorders.filter.${f}`)}
            </MenuItem>
          ))}
        </SelectField>
        <TextField size="small" label={t('preorders.search')} value={search} onChange={(e) => setSearch(e.target.value)} sx={{ flex: 1, maxWidth: 360 }} />
        <Box sx={{ flexGrow: 1 }} />
        {manage && (
          <Tooltip title={t('preorders.allocateHint')}>
            <span>
              <Button startIcon={<InventoryIcon />} disabled={allocate.isPending} onClick={() => allocate.mutate()}>
                {t('preorders.allocate')}
              </Button>
            </span>
          </Tooltip>
        )}
        {manage && (
          <Button variant="contained" startIcon={<AddIcon />} disabled={!bookingSite} onClick={() => setBookOpen(true)}>
            {t('preorders.book')}
          </Button>
        )}
      </Stack>
      {manage && !bookingSite && multiSite && (
        <Alert severity="info" sx={{ mb: 2 }}>
          {t('preorders.pickSite')}
        </Alert>
      )}
      {message && (
        <Alert severity={message.severity} sx={{ mb: 2 }} onClose={() => setMessage(null)}>
          {message.text}
        </Alert>
      )}
      {list.isLoading ? (
        <CircularProgress />
      ) : list.error ? (
        <Alert severity="error">{(list.error as Error).message}</Alert>
      ) : rows.length === 0 ? (
        <Typography color="text.secondary">{t('preorders.empty')}</Typography>
      ) : (
        <Box sx={{ overflowX: 'auto' }}>
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>{t('preorders.columns.id')}</TableCell>
                <TableCell>{t('preorders.columns.booked')}</TableCell>
                <TableCell>{t('preorders.columns.customer')}</TableCell>
                {multiSite && <TableCell>{t('preorders.columns.site')}</TableCell>}
                <TableCell>{t('preorders.columns.items')}</TableCell>
                <TableCell>{t('preorders.columns.setAside')}</TableCell>
                <TableCell>{t('preorders.columns.status')}</TableCell>
                <TableCell align="right">{t('preorders.columns.total')}</TableCell>
                <TableCell align="right">{t('preorders.columns.paid')}</TableCell>
                <TableCell align="center">{t('preorders.columns.told')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {rows.map((r) => (
                <TableRow key={r.id} hover sx={{ cursor: 'pointer' }} onClick={() => onOpen(r.id)}>
                  <TableCell>{r.id}</TableCell>
                  <TableCell>{fmt.date(r.bookedAt)}</TableCell>
                  <TableCell>
                    <Typography variant="body2">{r.customerName}</Typography>
                    {r.customerPhone && (
                      <Typography variant="caption" color="text.secondary">
                        {r.customerPhone}
                      </Typography>
                    )}
                  </TableCell>
                  {multiSite && <TableCell>{r.siteName}</TableCell>}
                  <TableCell>{r.items}</TableCell>
                  <TableCell>{t('preorders.setAsideOf', { setAside: fmt.number(r.setAside), quantity: fmt.number(r.quantity) })}</TableCell>
                  <TableCell>
                    <PreOrderStatusChip status={r.status} />
                  </TableCell>
                  <TableCell align="right">{fmt.money(r.total)}</TableCell>
                  <TableCell align="right">{fmt.money(r.paid)}</TableCell>
                  <TableCell align="center">
                    {r.customerToldAt && (
                      <Tooltip title={fmt.dateTime(r.customerToldAt)}>
                        <CheckIcon fontSize="small" color="success" />
                      </Tooltip>
                    )}
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </Box>
      )}
      {bookingSite && (
        <BookPreOrderDialog
          open={bookOpen}
          siteId={bookingSite.id}
          siteName={multiSite ? bookingSite.name : undefined}
          onClose={() => setBookOpen(false)}
          onBooked={(id, depositError) => {
            setBookOpen(false);
            void qc.invalidateQueries({ queryKey: ['preorders'] });
            void qc.invalidateQueries({ queryKey: ['preorder-products'] });
            if (depositError) setMessage({ severity: 'warning', text: t('preorders.bookDialog.depositFailed', { error: depositError }) });
            onOpen(id);
          }}
        />
      )}
    </Box>
  );
}

function ProductsTab() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { siteId, multiSite } = useSite();
  const gameName = useGameName();
  const rows = useQuery({
    queryKey: ['preorder-products', siteId ?? null],
    queryFn: () => api.preOrderProducts(siteId),
  });

  if (rows.isLoading) return <CircularProgress />;
  if (rows.error) return <Alert severity="error">{(rows.error as Error).message}</Alert>;
  if (!rows.data?.length) return <Typography color="text.secondary">{t('preorders.products.empty')}</Typography>;
  return (
    <Box>
      <Typography variant="body2" color="text.secondary" sx={{ mb: 1 }}>
        {t('preorders.products.hint')}
      </Typography>
      <Box sx={{ overflowX: 'auto' }}>
        <Table size="small">
          <TableHead>
            <TableRow>
              <TableCell>{t('preorders.products.columns.product')}</TableCell>
              {multiSite && <TableCell>{t('preorders.products.columns.site')}</TableCell>}
              <TableCell align="right">{t('preorders.products.columns.preOrders')}</TableCell>
              <TableCell align="right">{t('preorders.products.columns.preOrdered')}</TableCell>
              <TableCell align="right">{t('preorders.products.columns.setAside')}</TableCell>
              <TableCell align="right">{t('preorders.products.columns.waiting')}</TableCell>
              <TableCell align="right">{t('preorders.products.columns.free')}</TableCell>
              <TableCell align="right">{t('preorders.products.columns.onOrder')}</TableCell>
              <TableCell>{t('preorders.products.columns.expected')}</TableCell>
              <TableCell align="right">{t('preorders.products.columns.short')}</TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            {rows.data.map((r) => (
              <TableRow key={`${r.productId}:${r.siteId}`}>
                <TableCell>
                  <Typography variant="body2">{r.name}</Typography>
                  <Typography variant="caption" color="text.secondary">
                    {[gameName(r.game), r.setCode].filter(Boolean).join(' · ')}
                  </Typography>
                </TableCell>
                {multiSite && <TableCell>{r.siteName}</TableCell>}
                <TableCell align="right">{fmt.number(r.preOrders)}</TableCell>
                <TableCell align="right">{fmt.number(r.preOrdered)}</TableCell>
                <TableCell align="right">{fmt.number(r.setAside)}</TableCell>
                <TableCell align="right">{fmt.number(r.waiting)}</TableCell>
                <TableCell align="right">{fmt.number(r.freeOnHand)}</TableCell>
                <TableCell align="right">{fmt.number(r.onOrder)}</TableCell>
                <TableCell>{r.expectedAt ? fmt.date(dayOnly(r.expectedAt)) : ''}</TableCell>
                <TableCell align="right">
                  <Typography variant="body2" color={r.short > 0 ? 'error' : undefined} fontWeight={r.short > 0 ? 600 : undefined}>
                    {fmt.number(r.short)}
                  </Typography>
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </Box>
    </Box>
  );
}
