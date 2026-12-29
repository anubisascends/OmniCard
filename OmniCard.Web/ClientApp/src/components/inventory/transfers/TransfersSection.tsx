import { useDeferredValue, useState } from 'react';
import { Link as RouterLink, useSearchParams } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import {
  Alert,
  Box,
  Button,
  Chip,
  LinearProgress,
  Link,
  Stack,
  Tab,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Tabs,
  TextField,
  Typography,
} from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import { api } from '../../../api/client';
import { useSite } from '../../../context/SiteContext';
import { usePermissions } from '../../../context/usePermissions';
import { useFormatters } from '../../../i18n/format';
import { useBarcodeWedge } from '../../../lib/barcodeWedge';
import { TRANSFER_VIEWS, type TransferView as View } from '../../../lib/transferModel';
import { TransferDialog } from './TransferDialog';
import { TransferStatusChip, useTransferSites } from './transferParts';
import { TransferView } from './TransferView';

/**
 * Inventory ▸ Transfers (OmniCard Server): stock on its way between the store's sites. The tab is `?view=`, an open
 * transfer `?transfer=<id>` (what a notification links to).
 */
export function TransfersSection() {
  const { t } = useTranslation();
  const { can, isAdmin } = usePermissions();
  const sites = useTransferSites();
  const [params, setParams] = useSearchParams();
  const [adding, setAdding] = useState(false);
  const picked = params.get('view') as View | null;
  const view = picked && TRANSFER_VIEWS.includes(picked) ? picked : 'incoming';
  const open = Number(params.get('transfer')) || null;
  const single = !!sites.data && sites.data.length < 2;

  return (
    <Stack spacing={2}>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} alignItems={{ sm: 'center' }}>
        <Box sx={{ flexGrow: 1 }}>
          <Typography variant="h4" component="h1">{t('inventory.transfers.title')}</Typography>
          <Typography variant="body2" color="text.secondary">{t('inventory.transfers.intro')}</Typography>
        </Box>
        {!open && can('transfers.manage') && (
          <Button variant="contained" startIcon={<AddIcon />} disabled={!sites.data || single} onClick={() => setAdding(true)}>
            {t('inventory.transfers.new')}
          </Button>
        )}
      </Stack>
      {single && (
        <Alert
          severity="info"
          action={isAdmin ? <Button color="inherit" size="small" component={RouterLink} to="/settings/sites">{t('inventory.transfers.openSites')}</Button> : undefined}
        >
          {t('inventory.transfers.needTwoSites')}
        </Alert>
      )}
      {open ? (
        <TransferView key={open} id={open} onBack={() => setParams(picked ? { view: picked } : {})} />
      ) : (
        <TransferList view={view} onView={(v) => setParams({ view: v }, { replace: true })} onOpen={(id) => setParams({ view, transfer: String(id) })} />
      )}
      {adding && <TransferDialog onClose={() => setAdding(false)} />}
    </Stack>
  );
}

function TransferList({ view, onView, onOpen }: { view: View; onView: (v: View) => void; onOpen: (id: number) => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { siteId } = useSite();
  const [search, setSearch] = useState('');
  const q = useDeferredValue(search.trim());
  const incoming = useQuery({ queryKey: ['transfers-incoming', siteId ?? null], queryFn: () => api.incomingTransferCount(siteId) });
  const list = useQuery({
    queryKey: ['stock-transfers', view, siteId ?? null, q],
    queryFn: () => api.transfers(view, siteId, q || undefined),
    refetchInterval: 60_000,
  });
  // The barcode on a packing slip is the transfer's number: scanning it opens the transfer, else searches for it.
  useBarcodeWedge(async (code) => {
    const number = code.trim().toUpperCase();
    const found = await api.transfers(undefined, siteId, number).catch(() => []);
    const match = found.find((r) => r.transferNumber === number);
    if (match) onOpen(match.id);
    else setSearch(number);
  });
  const rows = list.data ?? [];

  return (
    <Stack spacing={2}>
      <Tabs value={view} onChange={(_, v: View) => onView(v)} variant="scrollable" allowScrollButtonsMobile>
        {TRANSFER_VIEWS.map((v) => (
          <Tab
            key={v}
            value={v}
            label={
              v === 'incoming' && incoming.data ? (
                <Stack direction="row" spacing={1} alignItems="center">
                  <span>{t(`inventory.transfers.views.${v}`)}</span>
                  <Chip size="small" color="secondary" label={fmt.number(incoming.data)} />
                </Stack>
              ) : (
                t(`inventory.transfers.views.${v}`)
              )
            }
          />
        ))}
      </Tabs>
      <TextField size="small" label={t('inventory.transfers.search')} value={search} onChange={(e) => setSearch(e.target.value)} sx={{ maxWidth: 420 }} />
      {list.isLoading && <LinearProgress />}
      {list.error && <Alert severity="error">{list.error.message}</Alert>}
      {list.data && rows.length === 0 && (
        <Typography color="text.secondary">{t(q ? 'inventory.transfers.noMatch' : `inventory.transfers.empty.${view}`)}</Typography>
      )}
      {rows.length > 0 && (
        <Box sx={{ overflowX: 'auto' }}>
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>{t('inventory.transfers.columns.number')}</TableCell>
                <TableCell>{t('inventory.transfers.columns.from')}</TableCell>
                <TableCell>{t('inventory.transfers.columns.to')}</TableCell>
                <TableCell align="right">{t('inventory.transfers.columns.copies')}</TableCell>
                <TableCell>{t('inventory.transfers.columns.shipping')}</TableCell>
                <TableCell>{t('inventory.transfers.columns.date')}</TableCell>
                <TableCell>{t('inventory.transfers.columns.status')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {rows.map((r) => (
                <TableRow key={r.id} hover sx={{ cursor: 'pointer' }} onClick={() => onOpen(r.id)}>
                  <TableCell sx={{ whiteSpace: 'nowrap' }}>
                    <Link component={RouterLink} to={`/inventory/transfers?view=${view}&transfer=${r.id}`} onClick={(e) => e.stopPropagation()} underline="hover">
                      {r.transferNumber}
                    </Link>
                  </TableCell>
                  <TableCell>{r.fromSiteName}</TableCell>
                  <TableCell>{r.toSiteName}</TableCell>
                  <TableCell align="right">{fmt.number(r.copies)}</TableCell>
                  <TableCell>{[r.carrierOrCourier, r.trackingNumber].filter(Boolean).join(' · ')}</TableCell>
                  <TableCell sx={{ whiteSpace: 'nowrap' }}>{fmt.dateTime(r.cancelledAt ?? r.receivedAt ?? r.dispatchedAt ?? r.createdAt)}</TableCell>
                  <TableCell><TransferStatusChip status={r.status} /></TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </Box>
      )}
    </Stack>
  );
}
