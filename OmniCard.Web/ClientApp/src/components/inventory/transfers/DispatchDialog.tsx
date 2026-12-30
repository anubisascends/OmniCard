import { useState } from 'react';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import {
  Alert,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Typography,
} from '@mui/material';
import { ApiError, api } from '../../../api/client';
import type { StockTransferDto } from '../../../api/types';
import { useFormatters } from '../../../i18n/format';
import { useIsPhone } from '../../../lib/responsive';
import { parseCount } from '../../../lib/transferModel';
import { usePrintingText } from './transferParts';

/**
 * Sends a transfer off: how many of each item really go (0 leaves an item out), and the courier. Copies that are listed
 * for sale have their listings ended first, once the user has said so. Mount it only while it's open.
 */
export function DispatchDialog({ transfer, onClose, onDone, onConflict }: {
  transfer: StockTransferDto;
  onClose: () => void;
  onDone: (t: StockTransferDto) => void;
  onConflict: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const phone = useIsPhone();
  const printing = usePrintingText();
  const [carrier, setCarrier] = useState(transfer.carrierOrCourier ?? '');
  const [tracking, setTracking] = useState(transfer.trackingNumber ?? '');
  const [counts, setCounts] = useState<Record<number, string>>(() =>
    Object.fromEntries(transfer.items.map((i) => [i.id, String(Math.min(i.quantityRequested, i.available ?? i.quantityRequested))])),
  );
  const [listed, setListed] = useState<string | null>(null);

  const dispatch = useMutation({
    mutationFn: (endListings: boolean) =>
      api.dispatchTransfer(transfer.id, {
        revision: transfer.revision,
        lines: transfer.items.map((i) => ({ itemId: i.id, quantity: parseCount(counts[i.id]) ?? 0 })),
        carrierOrCourier: carrier.trim() || null,
        trackingNumber: tracking.trim() || null,
        endListings,
      }),
    onSuccess: (saved) => {
      onDone(saved);
      onClose();
    },
    onError: (error) => {
      const needsListingsEnded = error instanceof ApiError && (error.body as { code?: string } | undefined)?.code === 'listed';
      setListed(needsListingsEnded ? error.message : null);
      if (!needsListingsEnded) onConflict();
    },
  });

  const bad = (id: number, available: number) => {
    const n = parseCount(counts[id]);
    return n == null || n > available;
  };
  const total = transfer.items.reduce((sum, i) => sum + (parseCount(counts[i.id]) ?? 0), 0);

  return (
    <Dialog open onClose={onClose} maxWidth="md" fullWidth fullScreen={phone}>
      <DialogTitle>{t('inventory.transfers.dispatch.title', { number: transfer.transferNumber })}</DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2}>
          <Typography variant="body2" color="text.secondary">
            {t('inventory.transfers.dispatch.help', { site: transfer.toSiteName })}
          </Typography>
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>{t('inventory.transfers.columns.item')}</TableCell>
                <TableCell align="right">{t('inventory.transfers.columns.asked')}</TableCell>
                <TableCell align="right">{t('inventory.transfers.columns.available')}</TableCell>
                <TableCell>{t('inventory.transfers.columns.sending')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {transfer.items.map((i) => (
                <TableRow key={i.id}>
                  <TableCell>
                    {i.productName}
                    <Typography variant="caption" color="text.secondary" component="div">
                      {[printing(i), i.fromLocation].filter(Boolean).join(' · ')}
                    </Typography>
                    {!!i.listed && (
                      <Typography variant="caption" color="warning.main" component="div">
                        {t('inventory.transfers.listed', { count: i.listed })}
                      </Typography>
                    )}
                  </TableCell>
                  <TableCell align="right">{fmt.number(i.quantityRequested)}</TableCell>
                  <TableCell align="right">{fmt.number(i.available ?? 0)}</TableCell>
                  <TableCell>
                    <TextField
                      size="small"
                      value={counts[i.id]}
                      error={bad(i.id, i.available ?? 0)}
                      onChange={(e) => {
                        setCounts((c) => ({ ...c, [i.id]: e.target.value }));
                        setListed(null);
                      }}
                      sx={{ width: 90 }}
                      slotProps={{ htmlInput: { inputMode: 'numeric', 'aria-label': t('inventory.transfers.quantityOf', { name: i.productName }) } }}
                    />
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
            <TextField size="small" fullWidth label={t('inventory.transfers.carrier')} value={carrier} onChange={(e) => setCarrier(e.target.value)} />
            <TextField size="small" fullWidth label={t('inventory.transfers.tracking')} value={tracking} onChange={(e) => setTracking(e.target.value)} />
          </Stack>
          {listed ? <Alert severity="warning">{listed}</Alert> : dispatch.error && <Alert severity="error">{dispatch.error.message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button
          variant="contained"
          color={listed ? 'warning' : 'primary'}
          disabled={dispatch.isPending || total === 0 || transfer.items.some((i) => bad(i.id, i.available ?? 0))}
          onClick={() => dispatch.mutate(!!listed)}
        >
          {listed
            ? t('inventory.transfers.dispatch.endAndSend')
            : t('inventory.transfers.dispatch.send', { count: total, countText: fmt.number(total) })}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
