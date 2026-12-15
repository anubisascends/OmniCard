import { useQuery } from '@tanstack/react-query';
import {
  Alert,
  Button,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Typography,
} from '@mui/material';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { CustomerDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';

/** What a customer was given out of inventory (gifts and giveaways to them), with what it cost and was worth. */
export function CustomerGiftsDialog({ customer, onClose }: { customer: CustomerDto | null; onClose: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const gifts = useQuery({
    queryKey: ['customer-gifts', customer?.id],
    queryFn: () => api.customerGifts(customer!.id),
    enabled: customer != null,
  });
  const rows = gifts.data ?? [];

  return (
    <Dialog open={customer != null} onClose={onClose} fullWidth maxWidth="md">
      <DialogTitle>{t('inventory.gifts.title', { name: customer?.name ?? '' })}</DialogTitle>
      <DialogContent>
        {gifts.isLoading ? (
          <CircularProgress />
        ) : gifts.error ? (
          <Alert severity="error">{(gifts.error as Error).message}</Alert>
        ) : rows.length === 0 ? (
          <Typography color="text.secondary">{t('inventory.gifts.empty')}</Typography>
        ) : (
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>{t('reports.writeOffs.columns.date')}</TableCell>
                <TableCell>{t('reports.writeOffs.columns.reason')}</TableCell>
                <TableCell>{t('reports.writeOffs.columns.name')}</TableCell>
                <TableCell align="right">{t('reports.writeOffs.columns.quantity')}</TableCell>
                <TableCell align="right">{t('reports.writeOffs.columns.cost')}</TableCell>
                <TableCell align="right">{t('reports.writeOffs.columns.market')}</TableCell>
                <TableCell>{t('reports.writeOffs.columns.note')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {rows.map((w) => (
                <TableRow key={w.id}>
                  <TableCell sx={{ whiteSpace: 'nowrap' }}>{fmt.date(w.createdAt)}</TableCell>
                  <TableCell>{t(`inventory.writeOff.reasons.${w.reason}`)}</TableCell>
                  <TableCell>{w.productName}</TableCell>
                  <TableCell align="right">{w.quantity}</TableCell>
                  <TableCell align="right">{w.unitCost != null ? fmt.money(w.totalCost) : '—'}</TableCell>
                  <TableCell align="right">{w.unitMarket != null ? fmt.money(w.totalMarket) : '—'}</TableCell>
                  <TableCell>{w.note}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.close')}</Button>
      </DialogActions>
    </Dialog>
  );
}
