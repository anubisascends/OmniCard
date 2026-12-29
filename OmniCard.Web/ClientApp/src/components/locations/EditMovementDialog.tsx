import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { keepPreviousData, useMutation, useQuery } from '@tanstack/react-query';
import {
  Alert,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,
  List,
  ListItemButton,
  ListItemText,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import DeleteIcon from '@mui/icons-material/Delete';
import UndoIcon from '@mui/icons-material/Undo';
import { api } from '../../api/client';
import type { LocationMovementCandidateDto, LocationMovementDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { LocationPickerField } from '../LocationPickerField';

/**
 * An admin corrects a movement: quantities, items taken off it, items it missed, where it went. The server moves the
 * stock to match in one go, or refuses (and says which item) when copies have been sold, moved, listed or reserved.
 */
export function EditMovementDialog({
  movement,
  onClose,
  onSaved,
}: {
  movement: LocationMovementDto;
  onClose: () => void;
  onSaved: (updated: LocationMovementDto) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const items = movement.items.filter((i) => !i.isRemoved);
  // Text while typing: an empty box is not a 0.
  const [quantities, setQuantities] = useState<Record<number, string>>(() =>
    Object.fromEntries(items.map((i) => [i.id, String(i.quantity)])),
  );
  const [added, setAdded] = useState<{ item: LocationMovementCandidateDto; quantity: string }[]>([]);
  const [toId, setToId] = useState<number | null>(movement.toLocationId ?? null);
  const [reason, setReason] = useState('');
  const [adding, setAdding] = useState(false);
  const [search, setSearch] = useState('');
  const [term, setTerm] = useState('');
  useEffect(() => {
    const timer = setTimeout(() => setTerm(search.trim()), 250);
    return () => clearTimeout(timer);
  }, [search]);
  const candidates = useQuery({
    queryKey: ['location-movement-candidates', movement.id, term],
    queryFn: () => api.locationMovementCandidates(movement.id, term),
    enabled: adding,
    placeholderData: keepPreviousData,
  });

  const whole = (text: string) => (/^\d+$/.test(text.trim()) ? Number(text) : NaN);
  const changedItems = items.filter((i) => whole(quantities[i.id]) !== i.quantity);
  const valid =
    items.every((i) => !Number.isNaN(whole(quantities[i.id]))) &&
    added.every((a) => whole(a.quantity) >= 1 && whole(a.quantity) <= a.item.available);
  const newDestination = toId != null && toId !== movement.toLocationId;
  const changed = changedItems.length > 0 || added.length > 0 || newDestination;
  const departments = [
    ...items.filter((i) => whole(quantities[i.id]) !== 0).map((i) => i.department),
    ...added.map((a) => a.item.department),
  ];

  const save = useMutation({
    mutationFn: () =>
      api.locationMovementEdit(movement.id, {
        reason: reason.trim(),
        revision: movement.revision,
        toLocationId: newDestination ? toId : null,
        items: changedItems.map((i) => ({ itemId: i.id, quantity: whole(quantities[i.id]) })),
        add: added.map((a) => ({ lotId: a.item.lotId, quantity: whole(a.quantity) })),
      }),
    onSuccess: onSaved,
  });
  const from = movement.fromLocationName ?? t('locations.movements.noLocation');

  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="md">
      <DialogTitle>{t('locations.movements.edit.title', { id: movement.id })}</DialogTitle>
      <DialogContent>
        <Stack spacing={2}>
          <Typography variant="body2" color="text.secondary">
            {t('locations.movements.edit.intro', { from })}
          </Typography>
          <LocationPickerField
            size="small"
            label={t('locations.movements.edit.destination')}
            value={toId}
            onChange={setToId}
            departments={departments}
            sx={{ maxWidth: 400 }}
          />
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>{t('locations.movements.columns.item')}</TableCell>
                <TableCell>{t('locations.movements.columns.department')}</TableCell>
                <TableCell align="right">{t('locations.movements.edit.was')}</TableCell>
                <TableCell>{t('locations.movements.columns.quantity')}</TableCell>
                <TableCell />
              </TableRow>
            </TableHead>
            <TableBody>
              {items.map((i) => {
                const removed = whole(quantities[i.id]) === 0;
                return (
                  <TableRow key={i.id}>
                    <TableCell sx={removed ? { textDecoration: 'line-through', color: 'text.disabled' } : undefined}>
                      {i.name}
                      <Typography variant="caption" color="text.secondary" component="div">
                        {i.detail}
                      </Typography>
                    </TableCell>
                    <TableCell>{t(`locations.departments.${i.department}`)}</TableCell>
                    <TableCell align="right">{fmt.number(i.quantity)}</TableCell>
                    <TableCell>
                      <TextField
                        size="small"
                        type="number"
                        value={quantities[i.id]}
                        error={Number.isNaN(whole(quantities[i.id]))}
                        onChange={(e) => setQuantities((q) => ({ ...q, [i.id]: e.target.value }))}
                        slotProps={{ htmlInput: { min: 0, 'aria-label': t('locations.movements.edit.quantityOf', { name: i.name }) } }}
                        sx={{ width: 90 }}
                      />
                    </TableCell>
                    <TableCell align="right">
                      <Tooltip title={removed ? t('locations.movements.edit.putBack') : t('locations.movements.edit.remove')}>
                        <IconButton
                          size="small"
                          aria-label={`${removed ? t('locations.movements.edit.putBack') : t('locations.movements.edit.remove')}: ${i.name}`}
                          onClick={() => setQuantities((q) => ({ ...q, [i.id]: removed ? String(i.quantity) : '0' }))}
                        >
                          {removed ? <UndoIcon fontSize="small" /> : <DeleteIcon fontSize="small" />}
                        </IconButton>
                      </Tooltip>
                    </TableCell>
                  </TableRow>
                );
              })}
              {added.map((a) => (
                <TableRow key={`add-${a.item.lotId}`}>
                  <TableCell>
                    {a.item.name}
                    <Typography variant="caption" color="success.main" component="div">
                      {[t('locations.movements.edit.added'), a.item.detail].filter(Boolean).join(' · ')}
                    </Typography>
                  </TableCell>
                  <TableCell>{t(`locations.departments.${a.item.department}`)}</TableCell>
                  <TableCell />
                  <TableCell>
                    <TextField
                      size="small"
                      type="number"
                      value={a.quantity}
                      error={!(whole(a.quantity) >= 1 && whole(a.quantity) <= a.item.available)}
                      helperText={t('locations.movements.edit.ofAvailable', { countText: fmt.number(a.item.available) })}
                      onChange={(e) =>
                        setAdded((list) => list.map((x) => (x.item.lotId === a.item.lotId ? { ...x, quantity: e.target.value } : x)))
                      }
                      slotProps={{ htmlInput: { min: 1, max: a.item.available, 'aria-label': t('locations.movements.edit.quantityOf', { name: a.item.name }) } }}
                      sx={{ width: 90 }}
                    />
                  </TableCell>
                  <TableCell align="right">
                    <IconButton
                      size="small"
                      aria-label={`${t('locations.movements.edit.remove')}: ${a.item.name}`}
                      onClick={() => setAdded((list) => list.filter((x) => x.item.lotId !== a.item.lotId))}
                    >
                      <DeleteIcon fontSize="small" />
                    </IconButton>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
          {adding ? (
            <Stack spacing={1}>
              <TextField
                size="small"
                autoFocus
                label={t('locations.movements.edit.findItem', { from })}
                value={search}
                onChange={(e) => setSearch(e.target.value)}
              />
              <List dense disablePadding sx={{ maxHeight: 200, overflowY: 'auto' }}>
                {(candidates.data ?? [])
                  .filter((c) => !added.some((a) => a.item.lotId === c.lotId))
                  .map((c) => (
                    <ListItemButton key={c.lotId} onClick={() => setAdded((list) => [...list, { item: c, quantity: '1' }])}>
                      <ListItemText
                        primary={c.name}
                        secondary={[c.detail, t('locations.movements.edit.available', { count: c.available, countText: fmt.number(c.available) })]
                          .filter(Boolean)
                          .join(' · ')}
                      />
                    </ListItemButton>
                  ))}
              </List>
              {candidates.data?.length === 0 && (
                <Typography variant="body2" color="text.secondary">
                  {t('locations.movements.edit.noneFound', { from })}
                </Typography>
              )}
            </Stack>
          ) : (
            <Button size="small" onClick={() => setAdding(true)} sx={{ alignSelf: 'flex-start' }}>
              {t('locations.movements.edit.addItem')}
            </Button>
          )}
          <TextField
            size="small"
            required
            multiline
            label={t('locations.movements.edit.reason')}
            helperText={t('locations.movements.edit.reasonHelp')}
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            slotProps={{ htmlInput: { maxLength: 500 } }}
          />
          {save.error && <Alert severity="error">{(save.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={!changed || !valid || !reason.trim() || save.isPending} onClick={() => save.mutate()}>
          {t('locations.movements.edit.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
