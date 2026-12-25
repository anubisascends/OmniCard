import { useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,
  InputAdornment,
  MenuItem,
  Stack,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import RemoveIcon from '@mui/icons-material/Remove';
import { useTranslation } from 'react-i18next';
import type { CustomerBuyListFinish, CustomerBuyListMatchSpecificity, KioskWantDto } from '../api/types';
import { CardImage } from '../components/CardImage';
import { SelectField } from '../components/SelectField';
import { useFormatters } from '../i18n/format';
import { ACCOUNT_KEY, type WantedCard } from './accountContext';
import { kioskApi, KioskApiError } from './kioskApi';

/** The server's own limit too (CustomerBuyListItem.MaxKioskQuantity). */
const MAX_QUANTITY = 20;
const CONDITIONS = ['NM', 'LP', 'MP', 'HP'];
const FINISHES: CustomerBuyListFinish[] = ['Any', 'NonFoil', 'Foil'];

/** What the customer wants of a card: a new request, or `existing` changed. */
export function WantDialog({
  card,
  existing,
  onClose,
  onSaved,
  onLost,
}: {
  card: WantedCard;
  existing?: KioskWantDto;
  onClose: () => void;
  onSaved: (saved: KioskWantDto) => void;
  /** The server signed the customer out meanwhile. */
  onLost: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const [printing, setPrinting] = useState<CustomerBuyListMatchSpecificity>(existing?.matchSpecificity ?? 'AnyPrinting');
  const [quantity, setQuantity] = useState(existing?.desiredQuantity ?? 1);
  const [finish, setFinish] = useState<CustomerBuyListFinish>(existing?.finish ?? (card.isFoil ? 'Foil' : 'Any'));
  const [condition, setCondition] = useState(existing?.minCondition ?? '');
  const [price, setPrice] = useState(existing?.maxPrice != null ? String(existing.maxPrice) : '');
  const [note, setNote] = useState(existing?.note ?? '');
  const badPrice = price !== '' && !(Number(price) > 0);
  const max = Math.max(MAX_QUANTITY, existing?.desiredQuantity ?? 0);

  const save = useMutation({
    gcTime: 0,
    mutationFn: () => {
      const want = {
        matchSpecificity: printing,
        finish,
        minCondition: condition || null,
        maxPrice: price === '' ? null : Number(price),
        desiredQuantity: quantity,
        note: note.trim() || null,
      };
      return existing
        ? kioskApi.account.updateWant(existing.id, want)
        : kioskApi.account.addWant({ ...want, key: card.key, game: card.game, cardId: card.cardId, name: card.name });
    },
    onSuccess: (saved) => {
      void qc.invalidateQueries({ queryKey: [ACCOUNT_KEY] });
      onSaved(saved);
    },
    onError: (err) => {
      if (err instanceof KioskApiError && err.code === 'signed-out') onLost();
    },
  });

  const printingName = [card.setName || card.setCode, card.number && `#${card.number}`].filter(Boolean).join(' ');
  return (
    <Dialog open onClose={onClose} maxWidth="sm" fullWidth aria-labelledby="kiosk-want">
      <DialogTitle id="kiosk-want">{card.name}</DialogTitle>
      <DialogContent>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={3}>
          <CardImage
            src={card.imageUri ?? undefined}
            alt={card.name}
            wrapperSx={{ flexShrink: 0, alignSelf: { xs: 'center', sm: 'flex-start' } }}
            sx={{ width: 160, aspectRatio: '0.716', objectFit: 'contain', borderRadius: 1 }}
          />
          <Stack spacing={2} sx={{ flexGrow: 1 }}>
            <Typography color="text.secondary">{t('kiosk.app.account.want.body')}</Typography>
            <ToggleButtonGroup
              exclusive
              fullWidth
              orientation="vertical"
              value={printing}
              aria-label={t('kiosk.app.account.want.printing')}
              onChange={(_, v: CustomerBuyListMatchSpecificity | null) => v && setPrinting(v)}
            >
              <ToggleButton value="AnyPrinting">{t('kiosk.app.account.want.anyPrinting')}</ToggleButton>
              <ToggleButton value="ExactPrinting">
                {printingName ? t('kiosk.app.account.want.onlyThis', { printing: printingName }) : t('kiosk.app.account.want.onlyThisCard')}
              </ToggleButton>
            </ToggleButtonGroup>
            <Stack direction="row" alignItems="center" spacing={1}>
              <Typography sx={{ flexGrow: 1 }}>{t('kiosk.app.account.want.quantity')}</Typography>
              <IconButton onClick={() => setQuantity((q) => Math.max(1, q - 1))} disabled={quantity <= 1} aria-label={t('kiosk.app.list.decrease')}>
                <RemoveIcon />
              </IconButton>
              <Typography variant="h6" sx={{ minWidth: 32, textAlign: 'center' }} data-testid="want-quantity">
                {fmt.number(quantity)}
              </Typography>
              <IconButton onClick={() => setQuantity((q) => Math.min(max, q + 1))} disabled={quantity >= max} aria-label={t('kiosk.app.list.increase')}>
                <AddIcon />
              </IconButton>
            </Stack>
            <SelectField
              label={t('kiosk.app.account.want.finish')}
              value={finish}
              onChange={(e) => setFinish(e.target.value as CustomerBuyListFinish)}
            >
              {FINISHES.map((f) => (
                <MenuItem key={f} value={f}>
                  {t(`kiosk.app.account.want.finishes.${f}`)}
                </MenuItem>
              ))}
            </SelectField>
            <SelectField
              label={t('kiosk.app.account.want.condition')}
              value={condition}
              onChange={(e) => setCondition(String(e.target.value))}
            >
              <MenuItem value="">{t('kiosk.app.browse.anyCondition')}</MenuItem>
              {CONDITIONS.map((c) => (
                <MenuItem key={c} value={c}>
                  {t('kiosk.app.account.want.orBetter', { condition: t(`common.conditions.${c}`) })}
                </MenuItem>
              ))}
            </SelectField>
            <TextField
              type="number"
              label={t('kiosk.app.account.want.maxPrice')}
              value={price}
              onChange={(e) => setPrice(e.target.value)}
              error={badPrice}
              inputProps={{ min: 0, step: '0.01', inputMode: 'decimal' }}
              InputProps={{ startAdornment: <InputAdornment position="start">$</InputAdornment> }}
            />
            <TextField
              label={t('kiosk.app.account.want.note')}
              value={note}
              onChange={(e) => setNote(e.target.value)}
              multiline
              inputProps={{ maxLength: 500 }}
              autoComplete="off"
            />
            {save.isError && <Alert severity="warning">{save.error.message}</Alert>}
          </Stack>
        </Stack>
      </DialogContent>
      <DialogActions sx={{ p: 2 }}>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button size="large" variant="contained" disabled={badPrice || save.isPending} onClick={() => save.mutate()}>
          {existing ? t('common.actions.save') : t('kiosk.app.account.addToBuyList')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
