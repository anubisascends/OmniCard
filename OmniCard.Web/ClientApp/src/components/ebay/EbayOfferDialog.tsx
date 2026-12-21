import { useEffect, useState } from 'react';
import {
  Alert,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  InputAdornment,
  MenuItem,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { ListingRowDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { SelectField } from '../SelectField';
import { clampOfferPercent } from './ebayModel';

/**
 * Sends a discount to a listing's interested buyers (eBay's watchers and cart abandoners). eBay chooses who gets
 * it and never tells the seller who they are; it says only how many offers went out.
 */
export function EbayOfferDialog({
  listing,
  onClose,
  onSent,
}: {
  listing: ListingRowDto | null;
  onClose: () => void;
  onSent: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [percent, setPercent] = useState('10');
  const [days, setDays] = useState(2);
  const [message, setMessage] = useState('');

  const send = useMutation({
    mutationFn: () =>
      api.ebaySendOffer({
        lotId: listing!.lotId,
        discountPercent: clampOfferPercent(Number(percent)),
        quantity: 1,
        durationDays: days,
        message: message.trim() || null,
      }),
    onSuccess: () => onSent(),
  });
  const { reset } = send;

  useEffect(() => {
    if (!listing) return;
    setPercent('10');
    setDays(2);
    setMessage('');
    reset();
  }, [listing, reset]);

  const pct = clampOfferPercent(Number(percent));
  const offerPrice = listing ? Math.round(listing.listedPrice * (100 - pct)) / 100 : 0;

  return (
    <Dialog open={!!listing} onClose={onClose} maxWidth="xs" fullWidth>
      <DialogTitle>{t('sales.ebayOffer.title')}</DialogTitle>
      <DialogContent>
        {listing && (
          <Stack spacing={2} sx={{ pt: 1 }}>
            <Typography variant="body2">
              {listing.name} · {fmt.money(listing.listedPrice)}
              {listing.watchCount != null && ` · ${t('sales.ebayOffer.watchers', { count: listing.watchCount })}`}
            </Typography>
            <TextField
              label={t('sales.ebayOffer.discount')}
              type="number"
              size="small"
              value={percent}
              onChange={(e) => setPercent(e.target.value)}
              slotProps={{
                input: { endAdornment: <InputAdornment position="end">%</InputAdornment> },
                htmlInput: { min: 5, max: 90 },
              }}
              helperText={t('sales.ebayOffer.offerPrice', { price: fmt.money(offerPrice) })}
            />
            <SelectField
              label={t('sales.ebayOffer.duration')}
              size="small"
              value={days}
              onChange={(e) => setDays(Number(e.target.value))}
            >
              {[1, 2, 3, 4, 5, 6, 7].map((d) => (
                <MenuItem key={d} value={d}>
                  {t('sales.ebayOffer.days', { count: d })}
                </MenuItem>
              ))}
            </SelectField>
            <TextField
              label={t('sales.ebayOffer.message')}
              size="small"
              multiline
              minRows={2}
              value={message}
              onChange={(e) => setMessage(e.target.value.slice(0, 2000))}
            />
            <Alert severity="info">{t('sales.ebayOffer.privacy')}</Alert>
            {send.isError && <Alert severity="error">{(send.error as Error).message}</Alert>}
            {send.isSuccess && (
              <Alert severity="success">{t('sales.ebayOffer.sent', { count: send.data.offersSent })}</Alert>
            )}
          </Stack>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{send.isSuccess ? t('common.actions.close') : t('common.actions.cancel')}</Button>
        {!send.isSuccess && (
          <Button variant="contained" disabled={send.isPending} onClick={() => send.mutate()}>
            {t('sales.ebayOffer.send')}
          </Button>
        )}
      </DialogActions>
    </Dialog>
  );
}
