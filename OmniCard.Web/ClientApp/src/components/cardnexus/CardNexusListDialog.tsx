import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  InputAdornment,
  LinearProgress,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import { api } from '../../api/client';
import type { CardNexusPreviewItemDto } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useFormatters } from '../../i18n/format';
import { refreshCardNexus } from './useCardNexus';

/** Rows with a price of their own to type; the others of a big selection follow OmniCard's price. */
const MAX_ROWS = 100;
const PRICE = /^\d+(\.\d{1,2})?$/;

/** Lists copies on CardNexus, or changes the price of ones there already. Mounted while open. */
export function CardNexusListDialog({ lotIds, onClose, onDone }: { lotIds: number[]; onClose: () => void; onDone?: () => void }) {
  const { t } = useTranslation();
  const preview = useQuery({
    queryKey: ['cardnexus-preview', lotIds],
    queryFn: () => api.cardNexusPreview(lotIds),
    staleTime: 0,
    gcTime: 0,
  });
  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="sm" data-testid="cardnexus-list-dialog">
      <DialogTitle>{t('sales.cardNexus.dialog.title')}</DialogTitle>
      {preview.data ? (
        <Form items={preview.data} onClose={onClose} onDone={onDone} />
      ) : (
        <DialogContent>
          {preview.isError ? <Alert severity="error">{(preview.error as Error).message}</Alert> : <LinearProgress />}
        </DialogContent>
      )}
    </Dialog>
  );
}

function Form({ items, onClose, onDone }: { items: CardNexusPreviewItemDto[]; onClose: () => void; onDone?: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { can } = usePermissions();
  const [prices, setPrices] = useState<Record<number, string>>(() =>
    Object.fromEntries(items.map((i) => [i.lotId, i.price == null ? '' : String(i.price)])),
  );
  const sellable = items.filter((i) => i.connected);
  const shown = sellable.slice(0, MAX_ROWS);
  const listed = items.filter((i) => i.isListed);
  const finish = () => {
    refreshCardNexus(qc);
    onDone?.();
    onClose();
  };
  const save = useMutation({
    mutationFn: () =>
      api.cardNexusList(sellable.map((i) => ({ lotId: i.lotId, price: prices[i.lotId]?.trim() ? Number(prices[i.lotId]) : null }))),
    onSuccess: finish,
  });
  const delist = useMutation({ mutationFn: () => api.cardNexusDelist(listed.map((i) => i.lotId)), onSuccess: finish });
  const bad = (i: CardNexusPreviewItemDto) => {
    const text = prices[i.lotId]?.trim();
    return !!text && !(PRICE.test(text) && Number(text) > 0);
  };
  const busy = save.isPending || delist.isPending;
  const error = save.error ?? delist.error;

  return (
    <>
      <DialogContent>
        <Stack spacing={2}>
          <Typography variant="body2" color="text.secondary">
            {t('sales.cardNexus.dialog.help')}
          </Typography>
          {sellable.length < items.length && (
            <Alert severity="warning">{t('sales.cardNexus.dialog.notConnected', { count: items.length - sellable.length })}</Alert>
          )}
          {shown.map((i) => (
            <Stack key={i.lotId} direction="row" spacing={2} alignItems="flex-start" justifyContent="space-between">
              <Box sx={{ minWidth: 0 }}>
                <Typography variant="body2" noWrap>
                  {i.name}
                </Typography>
                <Typography variant="caption" color="text.secondary" component="div">
                  {[i.setCode?.toUpperCase(), i.collectorNumber && `#${i.collectorNumber}`, i.condition, i.isFoil && t('common.labels.foil')]
                    .filter(Boolean)
                    .join(' · ')}
                </Typography>
                <Typography variant="caption" color={i.free ? 'text.secondary' : 'warning.main'} component="div">
                  {t('sales.cardNexus.dialog.free', { count: i.free })}
                </Typography>
              </Box>
              <TextField
                size="small"
                label={t('sales.cardNexus.dialog.price')}
                value={prices[i.lotId] ?? ''}
                error={bad(i)}
                onChange={(e) => setPrices((p) => ({ ...p, [i.lotId]: e.target.value }))}
                placeholder={i.omniCardPrice == null ? undefined : String(i.omniCardPrice)}
                helperText={
                  i.storePrice == null
                    ? t('sales.cardNexus.dialog.noPrice')
                    : i.omniCardPrice == null
                      ? t('sales.cardNexus.dialog.noRate', { price: fmt.money(i.storePrice) })
                      : i.omniCardPrice === i.storePrice
                        ? t('sales.cardNexus.dialog.omniCardPrice', { price: fmt.money(i.omniCardPrice, i.currency ?? undefined) })
                        : t('sales.cardNexus.dialog.converted', {
                            price: fmt.money(i.omniCardPrice, i.currency ?? undefined),
                            storePrice: fmt.money(i.storePrice),
                          })
                }
                slotProps={{
                  inputLabel: { shrink: true },
                  htmlInput: { inputMode: 'decimal', 'aria-label': t('sales.cardNexus.dialog.priceOf', { name: i.name }) },
                  input: { endAdornment: i.currency ? <InputAdornment position="end">{i.currency}</InputAdornment> : undefined },
                }}
                sx={{ width: 210, flexShrink: 0 }}
              />
            </Stack>
          ))}
          {sellable.length > shown.length && (
            <Typography variant="body2" color="text.secondary">
              {t('sales.cardNexus.dialog.more', { count: sellable.length - shown.length })}
            </Typography>
          )}
          {error && <Alert severity="error">{(error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        {listed.length > 0 && can('sales.listings.edit') && (
          <Button color="error" disabled={busy} onClick={() => delist.mutate()} sx={{ mr: 'auto' }}>
            {t('sales.cardNexus.delist')}
          </Button>
        )}
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={busy || sellable.length === 0 || shown.some(bad)} onClick={() => save.mutate()}>
          {listed.length === items.length ? t('common.actions.save') : t('sales.cardNexus.list')}
        </Button>
      </DialogActions>
    </>
  );
}
