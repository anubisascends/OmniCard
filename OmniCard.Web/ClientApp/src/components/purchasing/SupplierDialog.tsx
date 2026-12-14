import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Alert, Button, Chip, Dialog, DialogActions, DialogContent, DialogTitle, Stack, TextField } from '@mui/material';
import { api } from '../../api/client';
import type { PurchaseOrderStatus, SupplierDto, SupplierRequest } from '../../api/types';

const STATUS_COLORS: Record<PurchaseOrderStatus, 'default' | 'info' | 'warning' | 'success' | 'error'> = {
  Draft: 'default',
  Ordered: 'info',
  PartlyReceived: 'warning',
  Received: 'success',
  Cancelled: 'error',
};

/** An expected date (a calendar day, stored as midnight) as midday local time, so formatting never moves it a day. */
export const dayOnly = (iso: string) => `${iso.slice(0, 10)}T12:00:00`;

/** A purchase order's status as a coloured chip. */
export function PurchaseOrderStatusChip({ status }: { status: PurchaseOrderStatus }) {
  const { t } = useTranslation();
  return (
    <Chip
      size="small"
      color={STATUS_COLORS[status]}
      variant={status === 'Draft' ? 'outlined' : 'filled'}
      label={t(`purchasing.status.${status}`)}
    />
  );
}

const EMPTY: SupplierRequest = { name: '', contactName: '', email: '', phone: '', accountNumber: '', notes: '' };

/** Add or edit a supplier. `initial` null = a new one. */
export function SupplierDialog({
  open,
  initial,
  onClose,
  onSaved,
}: {
  open: boolean;
  initial: SupplierDto | null;
  onClose: () => void;
  onSaved?: (supplier: SupplierDto) => void;
}) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const [fields, setFields] = useState<SupplierRequest>(EMPTY);

  // Start from the supplier (or empty) each time the dialog opens.
  const [wasOpen, setWasOpen] = useState(false);
  if (open !== wasOpen) setWasOpen(open);
  if (open && !wasOpen) setFields(initial ? { ...EMPTY, ...initial } : EMPTY);

  const save = useMutation({
    mutationFn: () => api.purchasingSupplierSave(initial?.id ?? null, fields),
    onSuccess: (saved) => {
      qc.invalidateQueries({ queryKey: ['purchasing-suppliers'] });
      onClose();
      onSaved?.(saved);
    },
  });
  const field = (key: keyof SupplierRequest, label: string, extra?: object) => (
    <TextField
      label={label}
      value={fields[key] ?? ''}
      onChange={(e) => setFields((f) => ({ ...f, [key]: e.target.value }))}
      fullWidth
      {...extra}
    />
  );

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>{initial ? t('purchasing.suppliers.dialogEdit') : t('purchasing.suppliers.dialogNew')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          {field('name', t('purchasing.suppliers.name'), { required: true, autoFocus: true })}
          {field('contactName', t('purchasing.suppliers.contactName'))}
          <Stack direction="row" spacing={2}>
            {field('email', t('purchasing.suppliers.email'), { type: 'email' })}
            {field('phone', t('purchasing.suppliers.phone'))}
          </Stack>
          {field('accountNumber', t('purchasing.suppliers.accountNumber'))}
          {field('notes', t('purchasing.suppliers.notes'), { multiline: true, minRows: 2 })}
          {save.error && <Alert severity="error">{(save.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={!fields.name.trim() || save.isPending} onClick={() => save.mutate()}>
          {save.isPending ? t('common.states.saving') : t('common.actions.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
