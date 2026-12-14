import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { useQuery } from '@tanstack/react-query';
import {
  Box,
  Button,
  CircularProgress,
  MenuItem,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Typography,
} from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import { api } from '../../api/client';
import type { PurchaseOrderStatus } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useSite } from '../../context/SiteContext';
import { useFormatters } from '../../i18n/format';
import { SelectField } from '../SelectField';
import { PurchaseOrderHeaderDialog } from './PurchaseOrderHeaderDialog';
import { PurchaseOrderStatusChip, dayOnly } from './SupplierDialog';

const STATUSES: PurchaseOrderStatus[] = ['Draft', 'Ordered', 'PartlyReceived', 'Received', 'Cancelled'];

/** Purchasing ▸ Purchase orders: the site's orders (open ones by default), newest first. */
export function PurchaseOrdersTab() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const navigate = useNavigate();
  const { can } = usePermissions();
  const { siteId, multiSite } = useSite();
  const [status, setStatus] = useState('open');
  const [supplierId, setSupplierId] = useState<number | ''>('');
  const [creating, setCreating] = useState(false);
  const suppliers = useQuery({ queryKey: ['purchasing-suppliers'], queryFn: api.purchasingSuppliers });
  const orders = useQuery({
    queryKey: ['purchase-orders', siteId ?? null, status, supplierId],
    queryFn: () => api.purchaseOrders(siteId, status === 'all' ? undefined : status, supplierId || undefined),
  });

  return (
    <Box>
      <Stack direction="row" spacing={1.5} flexWrap="wrap" useFlexGap alignItems="center" sx={{ mb: 2 }}>
        <SelectField
          size="small"
          label={t('purchasing.orders.filterStatus')}
          value={status}
          onChange={(e) => setStatus(String(e.target.value))}
          sx={{ minWidth: 170 }}
        >
          <MenuItem value="open">{t('purchasing.orders.open')}</MenuItem>
          <MenuItem value="all">{t('purchasing.orders.all')}</MenuItem>
          {STATUSES.map((s) => (
            <MenuItem key={s} value={s}>
              {t(`purchasing.status.${s}`)}
            </MenuItem>
          ))}
        </SelectField>
        <SelectField
          size="small"
          label={t('purchasing.orders.filterSupplier')}
          value={supplierId}
          onChange={(e) => setSupplierId(e.target.value === '' ? '' : Number(e.target.value))}
          sx={{ minWidth: 200 }}
          slotProps={{ inputLabel: { shrink: true }, select: { displayEmpty: true } }}
        >
          <MenuItem value="">{t('purchasing.orders.anySupplier')}</MenuItem>
          {suppliers.data?.map((s) => (
            <MenuItem key={s.id} value={s.id}>
              {s.name}
            </MenuItem>
          ))}
        </SelectField>
        <Box sx={{ flex: 1 }} />
        {can('purchasing.manage') && (
          <Button variant="contained" startIcon={<AddIcon />} onClick={() => setCreating(true)}>
            {t('purchasing.orders.new')}
          </Button>
        )}
      </Stack>

      {orders.isLoading ? (
        <CircularProgress size={24} />
      ) : !orders.data?.length ? (
        <Typography color="text.secondary">{t('purchasing.orders.empty')}</Typography>
      ) : (
        <Box sx={{ overflowX: 'auto' }}>
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>{t('purchasing.orders.columns.order')}</TableCell>
                <TableCell>{t('purchasing.orders.columns.supplier')}</TableCell>
                {multiSite && <TableCell>{t('purchasing.orders.columns.site')}</TableCell>}
                <TableCell>{t('purchasing.orders.columns.reference')}</TableCell>
                <TableCell>{t('purchasing.orders.columns.status')}</TableCell>
                <TableCell>{t('purchasing.orders.columns.ordered')}</TableCell>
                <TableCell>{t('purchasing.orders.columns.expected')}</TableCell>
                <TableCell align="right">{t('purchasing.orders.columns.received')}</TableCell>
                <TableCell align="right">{t('purchasing.orders.columns.total')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {orders.data.map((o) => (
                <TableRow
                  key={o.id}
                  hover
                  sx={{ cursor: 'pointer' }}
                  onClick={() => navigate(`/purchasing/orders/${o.id}`)}
                >
                  <TableCell>{t('purchasing.orders.number', { id: o.id })}</TableCell>
                  <TableCell>{o.supplierName}</TableCell>
                  {multiSite && <TableCell>{o.siteName}</TableCell>}
                  <TableCell>{o.reference}</TableCell>
                  <TableCell>
                    <PurchaseOrderStatusChip status={o.status} />
                  </TableCell>
                  <TableCell>{o.orderedAt ? fmt.date(o.orderedAt) : ''}</TableCell>
                  <TableCell>{o.expectedAt ? fmt.date(dayOnly(o.expectedAt)) : ''}</TableCell>
                  <TableCell align="right">
                    {t('purchasing.orders.receivedOf', {
                      received: fmt.number(o.quantityReceived),
                      ordered: fmt.number(o.quantityOrdered),
                    })}
                  </TableCell>
                  <TableCell align="right">{fmt.money(o.total)}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </Box>
      )}

      <PurchaseOrderHeaderDialog
        open={creating}
        initial={null}
        onClose={() => setCreating(false)}
        onSaved={(o) => navigate(`/purchasing/orders/${o.id}`)}
      />
    </Box>
  );
}
