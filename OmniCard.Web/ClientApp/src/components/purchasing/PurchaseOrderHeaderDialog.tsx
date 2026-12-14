import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, Button, Dialog, DialogActions, DialogContent, DialogTitle, MenuItem, Stack, TextField, Typography } from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import { api } from '../../api/client';
import type { PurchaseOrderDto, PurchaseOrderFields } from '../../api/types';
import { useSite } from '../../context/SiteContext';
import { LocationPickerField } from '../LocationPickerField';
import { SelectField } from '../SelectField';
import { SupplierDialog } from './SupplierDialog';

/** The date part of an ISO timestamp, for a date box. */
const day = (iso?: string | null) => (iso ? iso.slice(0, 10) : '');

/**
 * A purchase order's header: supplier, site (new orders only), receiving location, reference, expected date,
 * shipping, fees and notes. `initial` null = a new order at the top bar's site (or the first writable one).
 */
export function PurchaseOrderHeaderDialog({
  open,
  initial,
  onClose,
  onSaved,
}: {
  open: boolean;
  initial: PurchaseOrderDto | null;
  onClose: () => void;
  onSaved: (order: PurchaseOrderDto) => void;
}) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const { siteId: topSiteId, sites, multiSite } = useSite();
  const writable = sites.filter((s) => s.access === 'Write');
  const suppliers = useQuery({ queryKey: ['purchasing-suppliers'], queryFn: api.purchasingSuppliers, enabled: open });
  const [fields, setFields] = useState<PurchaseOrderFields>({ supplierId: 0, shipping: 0, fees: 0 });
  const [siteId, setSiteId] = useState<number | undefined>(undefined);
  const [addingSupplier, setAddingSupplier] = useState(false);

  const [wasOpen, setWasOpen] = useState(false);
  if (open !== wasOpen) setWasOpen(open);
  if (open && !wasOpen) {
    setFields(
      initial
        ? {
            supplierId: initial.supplierId,
            receivingLocationId: initial.receivingLocationId ?? null,
            reference: initial.reference ?? '',
            expectedAt: day(initial.expectedAt),
            shipping: initial.shipping,
            fees: initial.fees,
            notes: initial.notes ?? '',
          }
        : { supplierId: 0, receivingLocationId: null, reference: '', expectedAt: '', shipping: 0, fees: 0, notes: '' },
    );
    setSiteId(
      initial?.siteId ??
        (topSiteId != null && writable.some((s) => s.id === topSiteId) ? topSiteId : writable[0]?.id),
    );
  }

  const status = initial?.status ?? 'Draft';
  const finished = status === 'Received' || status === 'Cancelled';
  const supplierLocked = status !== 'Draft';
  const firstSupplier = suppliers.data?.[0]?.id;
  const supplierId = fields.supplierId || (initial ? 0 : (firstSupplier ?? 0));

  const save = useMutation({
    mutationFn: () => {
      const body: PurchaseOrderFields = {
        ...fields,
        supplierId,
        reference: fields.reference?.trim() || null,
        notes: fields.notes?.trim() || null,
        expectedAt: fields.expectedAt || null,
      };
      return initial ? api.purchaseOrderUpdate(initial.id, body) : api.purchaseOrderCreate(siteId, body);
    },
    onSuccess: (order) => {
      qc.invalidateQueries({ queryKey: ['purchase-orders'] });
      qc.setQueryData(['purchase-order', order.id], order);
      onClose();
      onSaved(order);
    },
  });
  const money = (key: 'shipping' | 'fees', label: string) => (
    <TextField
      label={label}
      type="number"
      value={fields[key]}
      onChange={(e) => setFields((f) => ({ ...f, [key]: Math.max(0, Number(e.target.value) || 0) }))}
      disabled={finished}
      slotProps={{ htmlInput: { min: 0, step: 0.01 } }}
      fullWidth
    />
  );

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>{initial ? t('purchasing.header.editTitle') : t('purchasing.header.newTitle')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          {finished && <Alert severity="info">{t('purchasing.header.onlyNotes')}</Alert>}
          <Stack direction="row" spacing={1} alignItems="flex-start">
            <SelectField
              label={t('purchasing.header.supplier')}
              value={supplierId || ''}
              onChange={(e) => setFields((f) => ({ ...f, supplierId: Number(e.target.value) }))}
              disabled={supplierLocked}
              helperText={
                supplierLocked && !finished
                  ? t('purchasing.header.supplierLocked')
                  : suppliers.data?.length === 0
                    ? t('purchasing.header.noSuppliers')
                    : undefined
              }
              required
              fullWidth
            >
              {suppliers.data?.map((s) => (
                <MenuItem key={s.id} value={s.id}>
                  {s.name}
                </MenuItem>
              ))}
            </SelectField>
            {!supplierLocked && (
              <Button startIcon={<AddIcon />} onClick={() => setAddingSupplier(true)} sx={{ mt: 1, flexShrink: 0 }}>
                {t('purchasing.header.newSupplier')}
              </Button>
            )}
          </Stack>
          {multiSite && !initial && (
            <SelectField
              label={t('purchasing.header.site')}
              value={siteId ?? ''}
              onChange={(e) => {
                setSiteId(Number(e.target.value));
                setFields((f) => ({ ...f, receivingLocationId: null }));
              }}
              fullWidth
            >
              {writable.map((s) => (
                <MenuItem key={s.id} value={s.id}>
                  {s.name}
                </MenuItem>
              ))}
            </SelectField>
          )}
          <LocationPickerField
            label={t('purchasing.header.receivingLocation')}
            value={fields.receivingLocationId ?? null}
            onChange={(id) => setFields((f) => ({ ...f, receivingLocationId: id }))}
            emptyText={t('purchasing.header.none')}
            clearable
            disabled={finished}
            siteIds={siteId != null ? [siteId] : undefined}
          />
          <Typography variant="caption" color="text.secondary" sx={{ mt: '4px !important' }}>
            {t('purchasing.header.receivingLocationHint')}
          </Typography>
          <Stack direction="row" spacing={2}>
            <TextField
              label={t('purchasing.header.reference')}
              value={fields.reference ?? ''}
              onChange={(e) => setFields((f) => ({ ...f, reference: e.target.value }))}
              helperText={t('purchasing.header.referenceHint')}
              disabled={finished}
              fullWidth
            />
            <TextField
              label={t('purchasing.header.expected')}
              type="date"
              value={fields.expectedAt ?? ''}
              onChange={(e) => setFields((f) => ({ ...f, expectedAt: e.target.value }))}
              disabled={finished}
              slotProps={{ inputLabel: { shrink: true } }}
              sx={{ width: 190, flexShrink: 0 }}
            />
          </Stack>
          <Stack direction="row" spacing={2}>
            {money('shipping', t('purchasing.header.shipping'))}
            {money('fees', t('purchasing.header.fees'))}
          </Stack>
          <Typography variant="caption" color="text.secondary" sx={{ mt: '4px !important' }}>
            {t('purchasing.header.extrasHint')}
          </Typography>
          <TextField
            label={t('purchasing.header.notes')}
            value={fields.notes ?? ''}
            onChange={(e) => setFields((f) => ({ ...f, notes: e.target.value }))}
            multiline
            minRows={2}
            fullWidth
          />
          {save.error && <Alert severity="error">{(save.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button
          variant="contained"
          disabled={!supplierId || (!initial && siteId == null) || save.isPending}
          onClick={() => save.mutate()}
        >
          {save.isPending ? t('common.states.saving') : t('common.actions.save')}
        </Button>
      </DialogActions>
      <SupplierDialog
        open={addingSupplier}
        initial={null}
        onClose={() => setAddingSupplier(false)}
        onSaved={(s) => setFields((f) => ({ ...f, supplierId: s.id }))}
      />
    </Dialog>
  );
}
