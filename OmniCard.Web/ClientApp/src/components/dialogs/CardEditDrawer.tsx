import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Autocomplete,
  Box,
  Button,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  Drawer,
  FormControlLabel,
  MenuItem,
  Stack,
  Switch,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import DriveFileMoveIcon from '@mui/icons-material/DriveFileMove';
import SwapHorizIcon from '@mui/icons-material/SwapHoriz';
import SellIcon from '@mui/icons-material/Sell';
import CallSplitIcon from '@mui/icons-material/CallSplit';
import ShowChartIcon from '@mui/icons-material/ShowChart';
import RemoveCircleOutlineIcon from '@mui/icons-material/RemoveCircleOutline';
import ReportProblemOutlinedIcon from '@mui/icons-material/ReportProblemOutlined';
import { WriteOffDialog } from '../inventory/WriteOffDialog';
import { usePermissions } from '../../context/usePermissions';
import { Snackbar } from '@mui/material';
import { api } from '../../api/client';
import { ENGLISH, LanguageSelect } from '../../lib/cardLanguages';
import { useFormatters } from '../../i18n/format';
import { CardImage } from '../CardImage';
import { TcgPlayerButton } from '../TcgPlayerLink';
import { LocationPickerDialog } from './LocationPickerDialog';
import { ListForSaleDialog } from './ListForSaleDialog';
import { PriceHistoryChart } from '../prices/PriceHistoryChart';

import { SlabSection } from '../slabs/SlabSection';
import HubIcon from '@mui/icons-material/Hub';
import { CardNexusChip } from '../cardnexus/CardNexusChip';
import { CardNexusListDialog } from '../cardnexus/CardNexusListDialog';
import { useCardNexusConnected } from '../cardnexus/useCardNexus';
import { SelectField } from '../SelectField';
const CONDITIONS = ['NM', 'LP', 'MP', 'HP', 'DMG'];

export function CardEditDrawer({ cardId, onClose }: { cardId: number | null; onClose: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const open = cardId != null;

  const cardQuery = useQuery({
    queryKey: ['card', cardId],
    queryFn: () => api.card(cardId!),
    enabled: open,
  });
  const locationsQuery = useQuery({ queryKey: ['locations', undefined], queryFn: () => api.locations() });
  const tagsQuery = useQuery({ queryKey: ['tags'], queryFn: api.tags });

  const [condition, setCondition] = useState('NM');
  const [language, setLanguage] = useState(ENGLISH);
  const [isFoil, setIsFoil] = useState(false);
  const [quantity, setQuantity] = useState(1);
  const [purchasePrice, setPurchasePrice] = useState<string>('');
  const [note, setNote] = useState<string>('');
  const [containerId, setContainerId] = useState<number | ''>('');
  // The lane picked with the location (a box split into lanes); null = Automatic. Only sent once picked.
  const [lane, setLane] = useState<string | null>(null);
  const [lanePicked, setLanePicked] = useState(false);
  const [tags, setTags] = useState<string[]>([]);
  const [moveOpen, setMoveOpen] = useState(false);
  const [priceOpen, setPriceOpen] = useState(false);

  const card = cardQuery.data;
  // A card in a site the user can only view is shown, but every change is disabled (the server
  // rejects them anyway).
  const cardLocation = locationsQuery.data?.find((l) => l.id === card?.containerId);
  const readOnly = cardLocation?.canWrite === false;
  useEffect(() => {
    if (card) {
      setCondition(card.condition);
      setLanguage(card.language ?? ENGLISH);
      setIsFoil(card.isFoil);
      setQuantity(card.quantity);
      setPurchasePrice(card.purchasePrice?.toString() ?? '');
      setNote(card.note ?? '');
      setContainerId(card.containerId ?? '');
      setLane(card.section ?? null);
      setLanePicked(false);
      setTags(card.tags);
    }
  }, [card]);

  const invalidate = () => {
    qc.invalidateQueries({ queryKey: ['collection'] });
    qc.invalidateQueries({ queryKey: ['location-cards'] });
    qc.invalidateQueries({ queryKey: ['locations'] });
    qc.invalidateQueries({ queryKey: ['dashboard'] });
  };

  const save = useMutation({
    mutationFn: async () => {
      if (!card) return;
      await api.cardUpdate(card.id, {
        condition,
        language,
        isFoil,
        foilType: card.foilType,
        quantity,
        purchasePrice: purchasePrice === '' ? null : Number(purchasePrice),
        note: note.trim() === '' ? null : note.trim(),
      });
      await api.cardSetTags(card.id, tags);
      if (containerId !== '' && (containerId !== card.containerId || (lanePicked && lane !== (card.section ?? null)))) {
        await api.cardMove([card.id], containerId as number, lane ?? undefined);
      }
    },
    onSuccess: () => {
      invalidate();
      onClose();
    },
  });

  const del = useMutation({
    mutationFn: () => api.cardDelete(card!.id),
    onSuccess: () => {
      invalidate();
      onClose();
    },
  });

  const [tradeToast, setTradeToast] = useState(false);
  const addToTrade = useMutation({
    mutationFn: () => api.tradeAddOwned(card!.id),
    onSuccess: (s) => {
      qc.setQueryData(['trade-session'], s);
      setTradeToast(true);
    },
  });

  const [listOpen, setListOpen] = useState(false);
  const [listToast, setListToast] = useState(false);
  const cardNexus = useCardNexusConnected();
  const [cardNexusOpen, setCardNexusOpen] = useState(false);
  const { can } = usePermissions();
  const [writeOffMode, setWriteOffMode] = useState<'all' | 'shrinkage' | null>(null);

  // Split-stack: move some copies of a stacked lot into a new loose lot (e.g. to place each in its
  // own binder slot). Only offered when the lot holds more than one copy.
  const [splitOpen, setSplitOpen] = useState(false);
  // Toast text after a split (null = hidden) — the count differs between the two split kinds.
  const [splitToast, setSplitToast] = useState<string | null>(null);
  const [splitQty, setSplitQty] = useState(1);
  const afterSplit = (toast: string) => {
    invalidate();
    // The new loose copies land in the binder's Unplaced pool — refresh those views too.
    qc.invalidateQueries({ queryKey: ['binder-unplaced'] });
    qc.invalidateQueries({ queryKey: ['binder'] });
    setSplitOpen(false);
    setSplitToast(toast);
    onClose();
  };
  const split = useMutation({
    mutationFn: () => api.cardSplit(card!.id, splitQty),
    onSuccess: () => afterSplit(t('dialogs.cardEdit.splitToast')),
  });
  // One click: every copy becomes its own lot (a stack of 4 → the original + 3 new singles).
  const splitSingles = useMutation({
    mutationFn: () => api.cardSplitSingles(card!.id),
    onSuccess: (r) => afterSplit(t('dialogs.cardEdit.splitSinglesToast', { count: r.lotIds.length + 1 })),
  });
  const splitting = split.isPending || splitSingles.isPending;
  const splitError = (split.error ?? splitSingles.error) as Error | null;

  return (
    <Drawer anchor="right" open={open} onClose={onClose}>
      <Box sx={{ width: { xs: '100vw', sm: 380 }, maxWidth: '100vw', p: 2, boxSizing: 'border-box' }}>
        {!card ? (
          <CircularProgress />
        ) : (
          <Stack spacing={2}>
            {readOnly && (
              <Alert severity="info">
                {t('dialogs.cardEdit.readOnlySite', { site: cardLocation?.siteName ?? '' })}
              </Alert>
            )}
            <Typography variant="h6">{card.name}</Typography>
            <Typography variant="body2" color="text.secondary">
              {card.setName} · #{card.number} · {card.rarity}
            </Typography>
            {card.imageUri && (
              <CardImage
                src={card.imageUri}
                alt={card.name}
                foil={isFoil}
                wrapperSx={{ alignSelf: 'center' }}
                sx={{ maxHeight: 260, objectFit: 'contain' }}
              />
            )}
            <Stack direction="row" spacing={1} sx={{ alignSelf: 'flex-start' }}>
              <Chip
                label={t(card.slab ? 'slabs.rawMarket' : 'dialogs.cardEdit.market', {
                  price: card.marketPrice ? fmt.money(card.marketPrice, 'USD') : t('dialogs.cardEdit.notAvailable'),
                })}
              />
              {card.listingStatus && (
                <Chip
                  color="warning"
                  variant="outlined"
                  icon={<SellIcon />}
                  label={card.listingStatus === 'Picked' ? t('dialogs.cardEdit.pickedForSale') : t('dialogs.cardEdit.listedForSale')}
                />
              )}
              <CardNexusChip status={card.cardNexusStatus} />
            </Stack>
            <TcgPlayerButton card={{ ...card, isFoil }} sx={{ alignSelf: 'flex-start' }} />
            {card.gameCardId && (
              <>
                <Button
                  size="small"
                  startIcon={<ShowChartIcon />}
                  onClick={() => setPriceOpen((o) => !o)}
                  sx={{ alignSelf: 'flex-start' }}
                >
                  {priceOpen ? t('collection.prices.hideHistory') : t('collection.prices.showHistory')}
                </Button>
                {priceOpen && (
                  <PriceHistoryChart target={{ game: card.game, cardId: card.gameCardId, foil: isFoil }} height={180} />
                )}
              </>
            )}
            {(card.slab || can('collection.edit')) && (
              <SlabSection
                card={card}
                readOnly={readOnly || !can('collection.edit')}
                onChanged={() => {
                  invalidate();
                  qc.invalidateQueries({ queryKey: ['card', card.id] });
                }}
              />
            )}
            <Divider />

            <SelectField
              label={t('common.labels.condition')}
              size="small"
              value={condition}
              onChange={(e) => setCondition(e.target.value)}
            >
              {CONDITIONS.map((c) => (
                <MenuItem key={c} value={c}>
                  {t(`common.conditions.${c}`)}
                </MenuItem>
              ))}
            </SelectField>

            <LanguageSelect game={card.game} value={language} onChange={setLanguage} fullWidth sx={{}} />

            <FormControlLabel
              control={<Switch checked={isFoil} onChange={(e) => setIsFoil(e.target.checked)} />}
              label={t('common.labels.foil')}
            />

            <TextField
              label={t('common.labels.quantity')}
              type="number"
              size="small"
              value={quantity}
              disabled={!!card.slab}
              onChange={(e) => setQuantity(Math.max(1, Number(e.target.value)))}
              inputProps={{ min: 1 }}
            />

            <TextField
              label={t('common.labels.purchasePrice')}
              type="number"
              size="small"
              value={purchasePrice}
              onChange={(e) => setPurchasePrice(e.target.value)}
              inputProps={{ step: '0.01', min: 0 }}
            />

            <TextField
              label={t('common.labels.note')}
              size="small"
              multiline
              minRows={2}
              value={note}
              onChange={(e) => setNote(e.target.value)}
              placeholder={t('dialogs.cardEdit.notePlaceholder')}
            />

            <Stack direction="row" spacing={1} alignItems="center">
              <Box sx={{ flexGrow: 1 }}>
                <Typography variant="caption" color="text.secondary">
                  {t('common.labels.location')}
                </Typography>
                <Typography variant="body2">
                  {(() => {
                    const name =
                      locationsQuery.data?.find((l) => l.id === containerId)?.name ??
                      card.containerName ??
                      t('dialogs.cardEdit.noLocation');
                    // Show the lane of a box split into lanes: "Red Box ▸ 2".
                    const hasLanes = (locationsQuery.data?.find((l) => l.id === containerId)?.lanes.length ?? 0) >= 2;
                    return hasLanes && lane
                      ? t('dialogs.locationPicker.laneSuffix', { location: name, lane })
                      : name;
                  })()}
                </Typography>
              </Box>
              <Button size="small" startIcon={<DriveFileMoveIcon />} onClick={() => setMoveOpen(true)} disabled={readOnly}>
                {t('common.actions.change')}
              </Button>
            </Stack>

            <Autocomplete
              multiple
              freeSolo
              size="small"
              options={(tagsQuery.data ?? []).map((t) => t.name)}
              value={tags}
              onChange={(_, v) => setTags(v)}
              renderInput={(params) => <TextField {...params} label={t('common.labels.tags')} />}
            />

            <Tooltip
              title={card.listingStatus ? t('dialogs.cardEdit.alreadyListedTooltip') : ''}
            >
              {/* span keeps the tooltip working while the button is disabled */}
              <span>
                <Button
                  variant="outlined"
                  startIcon={<SellIcon />}
                  onClick={() => setListOpen(true)}
                  disabled={!!card.listingStatus || readOnly}
                  fullWidth
                >
                  {card.listingStatus ? t('dialogs.cardEdit.alreadyListed') : t('dialogs.cardEdit.listForSale')}
                </Button>
              </span>
            </Tooltip>

            {cardNexus && can('sales.listings.create') && (
              <Button variant="outlined" startIcon={<HubIcon />} onClick={() => setCardNexusOpen(true)} disabled={readOnly} fullWidth>
                {t(card.cardNexusStatus ? 'sales.cardNexus.change' : 'sales.cardNexus.list')}
              </Button>
            )}

            <Button
              variant="outlined"
              startIcon={<SwapHorizIcon />}
              onClick={() => addToTrade.mutate()}
              disabled={addToTrade.isPending || readOnly}
            >
              {t('dialogs.cardEdit.addToTrade')}
            </Button>

            {card.quantity > 1 && (
              <Tooltip title={card.listingStatus ? t('dialogs.cardEdit.splitListedTooltip') : ''}>
                <span>
                  <Button
                    variant="outlined"
                    startIcon={<CallSplitIcon />}
                    onClick={() => { setSplitQty(1); setSplitOpen(true); }}
                    disabled={!!card.listingStatus || readOnly}
                    fullWidth
                  >
                    {t('dialogs.cardEdit.splitStack')}
                  </Button>
                </span>
              </Tooltip>
            )}

            {can('inventory.writeoff') && (
              <Tooltip title={card.listingStatus ? t('dialogs.cardEdit.writeOffListedTooltip') : ''}>
                <span>
                  <Button
                    variant="outlined"
                    color="warning"
                    startIcon={<RemoveCircleOutlineIcon />}
                    onClick={() => setWriteOffMode('all')}
                    disabled={!!card.listingStatus || readOnly}
                    fullWidth
                  >
                    {t('dialogs.cardEdit.writeOff')}
                  </Button>
                </span>
              </Tooltip>
            )}
            {can('inventory.writeoff') && (
              <Tooltip title={card.listingStatus ? t('dialogs.cardEdit.writeOffListedTooltip') : t('dialogs.cardEdit.recordShrinkageTooltip')}>
                <span>
                  <Button
                    variant="outlined"
                    color="warning"
                    startIcon={<ReportProblemOutlinedIcon />}
                    onClick={() => setWriteOffMode('shrinkage')}
                    disabled={!!card.listingStatus || readOnly}
                    fullWidth
                  >
                    {t('dialogs.cardEdit.recordShrinkage')}
                  </Button>
                </span>
              </Tooltip>
            )}

            {/* A failed save or delete says so (e.g. no permission to delete), rather than doing nothing. */}
            {(save.error || del.error) && (
              <Alert severity="error">{((save.error ?? del.error) as Error).message}</Alert>
            )}
            <Stack direction="row" spacing={1} justifyContent="space-between">
              <Button
                color="error"
                startIcon={<DeleteOutlineIcon />}
                onClick={() => {
                  if (confirm(t('dialogs.cardEdit.deleteConfirm', { name: card.name })))
                    del.mutate();
                }}
                disabled={del.isPending || readOnly}
              >
                {t('common.actions.delete')}
              </Button>
              <Stack direction="row" spacing={1}>
                <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
                <Button variant="contained" onClick={() => save.mutate()} disabled={save.isPending || readOnly}>
                  {save.isPending ? t('common.states.saving') : t('common.actions.save')}
                </Button>
              </Stack>
            </Stack>
          </Stack>
        )}
      </Box>

      <Snackbar
        open={tradeToast}
        autoHideDuration={3000}
        onClose={() => setTradeToast(false)}
        message={t('dialogs.cardEdit.tradeToast')}
        anchorOrigin={{ vertical: 'bottom', horizontal: 'center' }}
      />

      <Snackbar
        open={listToast}
        autoHideDuration={3000}
        onClose={() => setListToast(false)}
        message={t('dialogs.cardEdit.listToast')}
        anchorOrigin={{ vertical: 'bottom', horizontal: 'center' }}
      />

      <Snackbar
        open={splitToast !== null}
        autoHideDuration={3000}
        onClose={() => setSplitToast(null)}
        message={splitToast}
        anchorOrigin={{ vertical: 'bottom', horizontal: 'center' }}
      />

      {card && (
        <Dialog open={splitOpen} onClose={() => setSplitOpen(false)} fullWidth maxWidth="xs">
          <DialogTitle>{t('dialogs.cardEdit.splitTitle', { name: card.name })}</DialogTitle>
          <DialogContent>
            <Stack spacing={2} sx={{ mt: 1 }}>
              <TextField
                label={t('dialogs.cardEdit.splitQtyLabel')}
                type="number"
                value={splitQty}
                onChange={(e) =>
                  setSplitQty(Math.min(card.quantity - 1, Math.max(1, Math.floor(Number(e.target.value) || 1))))
                }
                slotProps={{ htmlInput: { min: 1, max: card.quantity - 1, step: 1 } }}
                helperText={t('dialogs.cardEdit.splitHelper', {
                  split: splitQty,
                  remaining: card.quantity - splitQty,
                })}
                autoFocus
              />
              {splitError && (
                <Typography color="error" variant="body2">{splitError.message}</Typography>
              )}
            </Stack>
          </DialogContent>
          <DialogActions>
            <Button onClick={() => setSplitOpen(false)}>{t('common.actions.cancel')}</Button>
            <Tooltip title={t('dialogs.cardEdit.splitSinglesTooltip', { count: card.quantity - 1 })}>
              <span>
                <Button variant="outlined" onClick={() => splitSingles.mutate()} disabled={splitting}>
                  {t('dialogs.cardEdit.splitSingles', { count: card.quantity })}
                </Button>
              </span>
            </Tooltip>
            <Button variant="contained" onClick={() => split.mutate()} disabled={splitting}>
              {split.isPending ? t('dialogs.cardEdit.splitting') : t('dialogs.cardEdit.splitStack')}
            </Button>
          </DialogActions>
        </Dialog>
      )}

      {cardNexusOpen && card && <CardNexusListDialog lotIds={[card.id]} onClose={() => setCardNexusOpen(false)} />}
      <ListForSaleDialog
        target={
          listOpen && card
            ? { lotId: card.id, name: card.name, quantity: card.quantity, marketPrice: card.marketPrice, slab: card.slab }
            : null
        }
        onClose={() => setListOpen(false)}
        onListed={() => setListToast(true)}
      />

      <WriteOffDialog
        lotId={writeOffMode && card ? card.id : null}
        mode={writeOffMode ?? 'all'}
        onClose={() => setWriteOffMode(null)}
        onDone={() => {
          invalidate();
          onClose();
        }}
      />

      <LocationPickerDialog
        open={moveOpen}
        title={t('dialogs.cardEdit.moveTitle')}
        cardGames={card ? [card.game] : undefined}
        withLane
        onPick={(id, pickedLane) => {
          setContainerId(id);
          setLane(pickedLane ?? null);
          setLanePicked(true);
          setMoveOpen(false);
        }}
        onClose={() => setMoveOpen(false)}
      />
    </Drawer>
  );
}
