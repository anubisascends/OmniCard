import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Box, Button, Dialog, DialogActions, DialogContent, DialogTitle, Stack, TextField, Typography } from '@mui/material';
import { api, type LotFields } from '../../api/client';
import type { InventoryLotDto, ProductDto } from '../../api/types';
import { LocationPickerField } from '../LocationPickerField';
import { departmentOf } from '../../lib/locationDepartments';
import { useFormatters } from '../../i18n/format';
import { enterSaves, isSealedTcg, todayIso, type LotDefaults } from '../../lib/inventoryModel';

/** The lot as the form edits it (a received date is yyyy-MM-dd). */
function fromLot(lot: InventoryLotDto): LotFields {
  return {
    quantity: lot.quantity,
    unitCost: lot.unitCost ?? null,
    locationId: lot.locationId ?? null,
    source: lot.source ?? '',
    acquisitionDate: lot.acquisitionDate ? lot.acquisitionDate.slice(0, 10) : null,
    note: lot.note ?? '',
  };
}

function fromDefaults(productId: number, defaults?: LotDefaults): LotFields {
  return {
    quantity: 1,
    unitCost: defaults?.unitCostByProduct[productId] ?? null,
    locationId: defaults?.locationId ?? null,
    source: defaults?.source ?? '',
    acquisitionDate: defaults?.acquisitionDate || todayIso(),
    note: '',
  };
}

/**
 * Add or edit a lot of a product: quantity, unit cost (0 for a free copy), location, supplier, received date and a
 * note. Receive passes `defaults` (the last supplier, location and date, and this product's last cost) and shows the
 * product's summary; the quantity is focused and selected so a scan, a number and Enter receive the next item.
 */
export function LotDialog({
  open,
  product,
  initial,
  defaults,
  showSummary = false,
  onClose,
  onSaved,
}: {
  open: boolean;
  product: ProductDto;
  initial: InventoryLotDto | null;
  defaults?: LotDefaults;
  /** Show the product's picture, stock and price above the fields (Receive). */
  showSummary?: boolean;
  onClose: () => void;
  /** After a save: the lot (a new one as the server returned it) and the fields as sent. */
  onSaved?: (lot: InventoryLotDto | null, fields: LotFields) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const [fields, setFields] = useState<LotFields>(() => fromDefaults(product.id, defaults));

  // Start fresh each time the dialog opens (a new one starts from the defaults, not with the last one's fields).
  const [wasOpen, setWasOpen] = useState(false);
  if (open !== wasOpen) setWasOpen(open);
  if (open && !wasOpen) setFields(initial ? fromLot(initial) : fromDefaults(product.id, defaults));

  const save = useMutation({
    mutationFn: async (): Promise<InventoryLotDto | null> => {
      const body: LotFields = { ...fields, source: fields.source?.trim() || null, note: fields.note ?? '' };
      if (initial) {
        await api.inventoryUpdateLot(initial.id, body);
        return null;
      }
      return api.inventoryAddLot(product.id, body);
    },
    onSuccess: (lot) => {
      qc.invalidateQueries({ queryKey: ['inventory-lots', product.id] });
      qc.invalidateQueries({ queryKey: ['inventory-products'] });
      qc.invalidateQueries({ queryKey: ['inventory-valuation'] });
      onClose();
      onSaved?.(lot, fields);
    },
  });
  const valid = Number.isInteger(fields.quantity) && fields.quantity >= 1 && (fields.unitCost ?? 0) >= 0;
  const submit = () => {
    if (valid && !save.isPending) save.mutate();
  };

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>{initial ? t('inventory.lotDialog.editTitle') : t('inventory.lotDialog.addTitle')}</DialogTitle>
      <DialogContent>
        {showSummary && (
          <Stack direction="row" spacing={2} alignItems="center" sx={{ mb: 1 }} data-testid="lot-product-summary">
            {product.imageUri && (
              <Box
                component="img"
                src={product.imageUri}
                alt=""
                sx={{ width: 56, maxHeight: 72, objectFit: 'contain', borderRadius: 1, flexShrink: 0 }}
              />
            )}
            <Box sx={{ minWidth: 0 }}>
              <Typography variant="subtitle1" noWrap title={product.name}>
                {product.name}
              </Typography>
              <Typography variant="body2" color="text.secondary">
                {[
                  t(`inventory.retailCategories.${product.retailCategory}`, { defaultValue: product.retailCategory }),
                  isSealedTcg(product.retailCategory)
                    ? t(`inventory.categories.${product.category}`, { defaultValue: product.category })
                    : null,
                  product.brand,
                ]
                  .filter(Boolean)
                  .join(' · ')}
              </Typography>
              <Typography variant="body2" color="text.secondary">
                {t('inventory.lotDialog.summary', {
                  count: product.totalQuantity,
                  price: fmt.money(product.sellPrice ?? product.lastMarketPrice ?? null),
                })}
              </Typography>
            </Box>
          </Stack>
        )}
        <Stack
                    spacing={2}
          sx={{ mt: 1 }}
          onKeyDown={(e) => {
            if (enterSaves(e)) {
              e.preventDefault();
              submit();
            }
          }}
        >
          <TextField
            label={t('common.labels.quantity')}
            type="number"
            value={Number.isNaN(fields.quantity) ? '' : fields.quantity}
            onChange={(e) => setFields((f) => ({ ...f, quantity: e.target.value === '' ? NaN : Number(e.target.value) }))}
            onFocus={(e) => e.target.select()}
            slotProps={{ htmlInput: { min: 1, step: 1 } }}
            autoFocus
          />
          <TextField
            label={t('inventory.lotDialog.unitCost')}
            type="number"
            value={fields.unitCost ?? ''}
            onChange={(e) => setFields((f) => ({ ...f, unitCost: e.target.value === '' ? null : Number(e.target.value) }))}
            helperText={t('inventory.lotDialog.unitCostHelp')}
            slotProps={{ htmlInput: { min: 0, step: 0.01 } }}
          />
          <LocationPickerField
            label={t('inventory.lotDialog.locationOptional')}
            value={fields.locationId ?? null}
            onChange={(locationId) => setFields((f) => ({ ...f, locationId }))}
            clearable
            emptyText={t('inventory.lotDialog.none')}
            includeReadOnly
            departments={[departmentOf(product)]}
          />
          <TextField
            label={t('inventory.lotDialog.sourceOptional')}
            value={fields.source ?? ''}
            onChange={(e) => setFields((f) => ({ ...f, source: e.target.value }))}
          />
          <TextField
            label={t('inventory.lotDialog.receivedDate')}
            type="date"
            value={fields.acquisitionDate ?? ''}
            onChange={(e) => setFields((f) => ({ ...f, acquisitionDate: e.target.value || null }))}
            slotProps={{ inputLabel: { shrink: true }, htmlInput: { max: todayIso() } }}
          />
          <TextField
            label={t('inventory.lotDialog.noteOptional')}
            value={fields.note ?? ''}
            onChange={(e) => setFields((f) => ({ ...f, note: e.target.value }))}
            slotProps={{ htmlInput: { maxLength: 2000 } }}
          />
          {save.error && (
            <Typography color="error" variant="body2">
              {(save.error as Error).message}
            </Typography>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={!valid || save.isPending} onClick={submit}>
          {save.isPending ? t('common.states.saving') : initial ? t('common.actions.save') : t('inventory.lotDialog.add')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
