import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import {
  Alert,
  Box,
  Button,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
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
import ArrowBackIcon from '@mui/icons-material/ArrowBack';
import DownloadIcon from '@mui/icons-material/Download';
import { api } from '../../../api/client';
import type { StockTransferDto } from '../../../api/types';
import { usePermissions } from '../../../context/usePermissions';
import { useFormatters } from '../../../i18n/format';
import { DispatchDialog } from './DispatchDialog';
import { ReceiveTransfer } from './ReceiveTransfer';
import { TransferDialog } from './TransferDialog';
import { TransferStatusChip, usePrintingText } from './transferParts';

/** One transfer: its route and dates, its items, what can be done with it now, and receiving once it's on its way. */
export function TransferView({ id, onBack }: { id: number; onBack: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const printing = usePrintingText();
  const qc = useQueryClient();
  const { can } = usePermissions();
  const [dialog, setDialog] = useState<'edit' | 'dispatch' | 'cancel' | null>(null);
  // What the last action answered: held copies, pre-orders and copies without a location aren't part of the transfer itself.
  const [result, setResult] = useState<StockTransferDto | null>(null);
  const [saved, setSaved] = useState(false);
  const [round, setRound] = useState(0);
  const query = useQuery({ queryKey: ['stock-transfer', id], queryFn: () => api.transfer(id) });
  const reload = () => void qc.invalidateQueries({ queryKey: ['stock-transfer', id] });

  const done = (next: StockTransferDto) => {
    qc.setQueryData(['stock-transfer', id], next);
    setResult(next);
    setSaved(false);
    // Stock left or came back: every list, count and total may have changed.
    void qc.invalidateQueries({ predicate: (q) => q.queryKey[0] !== 'stock-transfer' });
  };
  const submit = useMutation({ mutationFn: (revision: number) => api.submitTransfer(id, revision), onSuccess: done, onError: reload });
  const pdf = useMutation({
    mutationFn: ({ kind, number }: { kind: 'packing-slip' | 'discrepancies'; number: string }) => api.transferPdf(id, kind, number),
  });

  const back = (
    <Button startIcon={<ArrowBackIcon />} onClick={onBack} sx={{ alignSelf: 'flex-start' }}>
      {t('inventory.transfers.back')}
    </Button>
  );
  if (query.isLoading) return <CircularProgress />;
  if (!query.data) {
    return (
      <Stack spacing={2}>
        {back}
        <Alert severity="error">{query.error?.message}</Alert>
      </Stack>
    );
  }

  const transfer = query.data;
  const waiting = transfer.status === 'Draft' || transfer.status === 'Requested';
  const sent = !!transfer.dispatchedAt;
  const finished = transfer.status === 'Received' || transfer.status === 'ReceivedWithDiscrepancy';
  const manage = can('transfers.manage');
  const mayCancel = transfer.canCancel && (waiting ? manage : can('transfers.cancel'));
  const receiving = transfer.canReceive && can('transfers.receive');
  const step = (key: string, at?: string | null, by?: string | null) =>
    at ? <Typography variant="body2">{t(`inventory.transfers.steps.${key}`, { when: fmt.dateTime(at), by: by ?? '' })}</Typography> : null;

  return (
    <Stack spacing={2}>
      {back}
      <Stack direction={{ xs: 'column', md: 'row' }} spacing={1} alignItems={{ md: 'center' }}>
        <Typography variant="h5" component="h2">{transfer.transferNumber}</Typography>
        <Box>
          <TransferStatusChip status={transfer.status} />
        </Box>
        <Box sx={{ flexGrow: 1 }} />
        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
          {transfer.items.length > 0 && transfer.status !== 'Cancelled' && (
            <Button startIcon={<DownloadIcon />} disabled={pdf.isPending} onClick={() => pdf.mutate({ kind: 'packing-slip', number: transfer.transferNumber })}>
              {t('inventory.transfers.packingSlip')}
            </Button>
          )}
          {transfer.status === 'ReceivedWithDiscrepancy' && (
            <Button startIcon={<DownloadIcon />} disabled={pdf.isPending} onClick={() => pdf.mutate({ kind: 'discrepancies', number: transfer.transferNumber })}>
              {t('inventory.transfers.discrepancySummary')}
            </Button>
          )}
          {mayCancel && (
            <Button color="error" onClick={() => setDialog('cancel')}>
              {t(waiting ? 'inventory.transfers.cancel.button' : 'inventory.transfers.cancel.recall')}
            </Button>
          )}
          {transfer.canEdit && manage && (
            <Button variant="outlined" onClick={() => setDialog('edit')}>{t('common.actions.edit')}</Button>
          )}
          {transfer.status === 'Draft' && transfer.isRequest && transfer.canEdit && manage && (
            <Button variant="contained" disabled={submit.isPending || transfer.items.length === 0} onClick={() => submit.mutate(transfer.revision)}>
              {t('inventory.transfers.submit')}
            </Button>
          )}
          {transfer.canDispatch && manage && (
            <Button variant="contained" disabled={transfer.items.length === 0} onClick={() => setDialog('dispatch')}>
              {t('inventory.transfers.dispatch.button')}
            </Button>
          )}
        </Stack>
      </Stack>

      <Box>
        <Typography>{t('inventory.transfers.route', { from: transfer.fromSiteName, to: transfer.toSiteName })}</Typography>
        {(transfer.carrierOrCourier || transfer.trackingNumber) && (
          <Typography variant="body2" color="text.secondary">
            {[transfer.carrierOrCourier, transfer.trackingNumber].filter(Boolean).join(' · ')}
          </Typography>
        )}
        {step(transfer.isRequest ? 'requested' : 'created', transfer.createdAt, transfer.createdByName)}
        {step('dispatched', transfer.dispatchedAt, transfer.dispatchedByName)}
        {step('received', transfer.receivedAt, transfer.receivedByName)}
        {step('cancelled', transfer.cancelledAt, transfer.cancelledByName)}
        {transfer.cancelReason && <Typography variant="body2">{t('inventory.transfers.cancel.because', { reason: transfer.cancelReason })}</Typography>}
        {transfer.notes && <Typography variant="body2" sx={{ mt: 1, whiteSpace: 'pre-wrap' }}>{transfer.notes}</Typography>}
      </Box>

      {(submit.error ?? pdf.error) && <Alert severity="error">{(submit.error ?? pdf.error)!.message}</Alert>}
      {saved && <Alert severity="success">{t('inventory.transfers.receive.saved')}</Alert>}
      {!!result?.unplaced && <Alert severity="warning">{t('inventory.transfers.cancel.unplaced', { count: result.unplaced })}</Alert>}
      {!!result?.preOrders?.length && (
        <Alert severity="info">
          {t('inventory.transfers.receive.preOrders')}
          {result.preOrders.map((p) => (
            <div key={`${p.orderId}-${p.productId}`}>
              {t('inventory.transfers.receive.preOrder', { quantity: fmt.number(p.quantity), name: p.productName, customer: p.customerName })}
            </div>
          ))}
        </Alert>
      )}
      {transfer.status === 'InTransit' && !receiving && <Alert severity="info">{t('inventory.transfers.onItsWay', { site: transfer.toSiteName })}</Alert>}

      {receiving ? (
        <ReceiveTransfer
          key={round}
          transfer={transfer}
          onDone={(next, completed) => {
            if (completed) done(next);
            else {
              qc.setQueryData(['stock-transfer', id], next);
              setSaved(true);
            }
          }}
          onReload={async () => {
            await qc.refetchQueries({ queryKey: ['stock-transfer', id] });
            setRound((n) => n + 1);
          }}
        />
      ) : transfer.items.length === 0 ? (
        <Typography color="text.secondary">{t('inventory.transfers.noItems')}</Typography>
      ) : (
        <Box sx={{ overflowX: 'auto' }}>
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>{t('inventory.transfers.columns.item')}</TableCell>
                <TableCell>{t('inventory.transfers.columns.fromLocation')}</TableCell>
                <TableCell align="right">{t('inventory.transfers.columns.asked')}</TableCell>
                {waiting && <TableCell align="right">{t('inventory.transfers.columns.available')}</TableCell>}
                {sent && <TableCell align="right">{t('inventory.transfers.columns.sent')}</TableCell>}
                {finished && <TableCell align="right">{t('inventory.transfers.columns.received')}</TableCell>}
                {finished && <TableCell>{t('inventory.transfers.columns.toLocation')}</TableCell>}
                <TableCell align="right">{t('inventory.transfers.columns.unitCost')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {transfer.items.map((i) => (
                <TableRow key={i.id}>
                  <TableCell>
                    {i.productName}
                    <Typography variant="caption" color="text.secondary" component="div">{printing(i)}</Typography>
                    {finished && i.discrepancyReason !== 'None' && (
                      <Typography variant="caption" color="warning.main" component="div">
                        {[t(`inventory.transfers.reasons.${i.discrepancyReason}`), i.discrepancyNotes].filter(Boolean).join(': ')}
                      </Typography>
                    )}
                  </TableCell>
                  <TableCell>{i.fromLocation}</TableCell>
                  <TableCell align="right">{fmt.number(i.quantityRequested)}</TableCell>
                  {waiting && (
                    <TableCell align="right" sx={{ color: (i.available ?? 0) < i.quantityRequested ? 'error.main' : undefined }}>
                      {fmt.number(i.available ?? 0)}
                    </TableCell>
                  )}
                  {sent && <TableCell align="right">{fmt.number(i.quantityDispatched)}</TableCell>}
                  {finished && <TableCell align="right">{fmt.number(i.quantityReceived)}</TableCell>}
                  {finished && <TableCell>{[i.toLocationName, i.toSection].filter(Boolean).join(' · ')}</TableCell>}
                  <TableCell align="right">{fmt.money(i.unitCost)}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </Box>
      )}

      {dialog === 'edit' && <TransferDialog transfer={transfer} onClose={() => setDialog(null)} />}
      {dialog === 'dispatch' && <DispatchDialog transfer={transfer} onClose={() => setDialog(null)} onDone={done} onConflict={reload} />}
      {dialog === 'cancel' && <CancelDialog transfer={transfer} waiting={waiting} onClose={() => setDialog(null)} onDone={done} onConflict={reload} />}
    </Stack>
  );
}

function CancelDialog({ transfer, waiting, onClose, onDone, onConflict }: {
  transfer: StockTransferDto;
  waiting: boolean;
  onClose: () => void;
  onDone: (t: StockTransferDto) => void;
  onConflict: () => void;
}) {
  const { t } = useTranslation();
  const [reason, setReason] = useState('');
  const cancel = useMutation({
    mutationFn: () => api.cancelTransfer(transfer.id, transfer.revision, reason.trim() || null),
    onSuccess: (next) => {
      onDone(next);
      onClose();
    },
    onError: onConflict,
  });
  const action = t(waiting ? 'inventory.transfers.cancel.button' : 'inventory.transfers.cancel.recall');
  return (
    <Dialog open onClose={onClose} maxWidth="xs" fullWidth>
      <DialogTitle>{action}</DialogTitle>
      <DialogContent>
        <DialogContentText sx={{ mb: 2 }}>
          {t(waiting ? 'inventory.transfers.cancel.help' : 'inventory.transfers.cancel.recallHelp', { number: transfer.transferNumber, site: transfer.fromSiteName })}
        </DialogContentText>
        <TextField size="small" fullWidth label={t('inventory.transfers.cancel.reason')} value={reason} onChange={(e) => setReason(e.target.value)} />
        {cancel.error && <Alert severity="error" sx={{ mt: 2 }}>{cancel.error.message}</Alert>}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('inventory.transfers.cancel.keep')}</Button>
        <Button color="error" variant="contained" disabled={cancel.isPending} onClick={() => cancel.mutate()}>{action}</Button>
      </DialogActions>
    </Dialog>
  );
}
