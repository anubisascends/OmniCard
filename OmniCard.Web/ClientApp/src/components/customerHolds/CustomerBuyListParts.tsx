import { useState } from 'react';
import { useMutation, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  FormControlLabel,
  IconButton,
  InputAdornment,
  MenuItem,
  Paper,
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
import EditIcon from '@mui/icons-material/Edit';
import InventoryIcon from '@mui/icons-material/Inventory';
import { api } from '../../api/client';
import type {
  BuyListPriority,
  CustomerBuyListBulkResultDto,
  CustomerBuyListFinish,
  CustomerBuyListItemDto,
  CustomerBuyListMatchSpecificity,
} from '../../api/types';
import { useSite } from '../../context/SiteContext';
import { usePermissions } from '../../context/usePermissions';
import { useFormatters } from '../../i18n/format';
import { CardImage } from '../CardImage';
import { GameSelector } from '../GameSelector';
import { SelectField } from '../SelectField';
import { IncludeSlabsCheckbox } from '../slabs/IncludeSlabsCheckbox';
import { useRefreshHolds } from './holdBits';

export const PRIORITIES: BuyListPriority[] = ['Normal', 'High', 'Grail'];
export const FINISHES: CustomerBuyListFinish[] = ['Any', 'NonFoil', 'Foil'];
export const CONDITIONS = ['NM', 'LP', 'MP', 'HP', 'DMG'];

/** A `date` value as the end of that day in the browser's time zone (a request lapses after it); '' → null. */
export function endOfDay(value: string): string | null {
  if (!value) return null;
  const d = new Date(`${value}T23:59:59`);
  return Number.isNaN(d.getTime()) ? null : d.toISOString();
}

function dateInput(iso: string | null | undefined): string {
  if (!iso) return '';
  const d = new Date(iso);
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
}

/** What a request takes, in words: "Any printing · Foil · LP or better · up to $5". */
function conditionsText(
  t: (key: string, options?: Record<string, unknown>) => string,
  item: CustomerBuyListItemDto,
  money: (v: number) => string,
): string {
  return [
    item.matchSpecificity === 'ExactPrinting' && item.setCode
      ? t('sales.customerBuyLists.exact', { set: item.setCode.toUpperCase(), number: item.collectorNumber ?? '' })
      : t('sales.customerBuyLists.anyPrinting'),
    item.finish !== 'Any' ? t(`sales.customerBuyLists.finish.${item.finish}`) : null,
    item.minCondition ? t('sales.customerBuyLists.minCondition', { condition: item.minCondition }) : null,
    item.includeSlabs ? t('slabs.wanted.chip') : null,
    item.maxPrice != null ? t('sales.customerBuyLists.maxPrice', { price: money(item.maxPrice) }) : null,
  ]
    .filter(Boolean)
    .join(' · ');
}

const statusColor = (s: CustomerBuyListItemDto['status']) =>
  s === 'Fulfilled' ? 'success' : s === 'PartiallyMatched' ? 'info' : s === 'Cancelled' ? 'default' : 'primary';

/** The cards customers are looking for: what each takes, wanted / had / held, and its actions. */
export function CustomerBuyListTable({
  items,
  showCustomer,
  onCustomer,
  onEdit,
  onStock,
  onRemove,
}: {
  items: CustomerBuyListItemDto[];
  showCustomer?: boolean;
  onCustomer?: (customerId: number) => void;
  onEdit: (item: CustomerBuyListItemDto) => void;
  onStock: (item: CustomerBuyListItemDto) => void;
  onRemove: (item: CustomerBuyListItemDto) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { can } = usePermissions();
  const canManage = can('sales.holds.manage');
  const { multiSite } = useSite();
  if (items.length === 0)
    return (
      <Typography color="text.secondary" sx={{ p: 2 }}>
        {t('sales.customerBuyLists.empty')}
      </Typography>
    );
  return (
    <Paper variant="outlined" sx={{ overflowX: 'auto' }}>
      <Table size="small">
        <TableHead>
          <TableRow>
            {showCustomer && <TableCell>{t('sales.holds.customer')}</TableCell>}
            <TableCell>{t('common.labels.name')}</TableCell>
            <TableCell>{t('sales.customerBuyLists.takes')}</TableCell>
            <TableCell align="right">{t('sales.customerBuyLists.wanted')}</TableCell>
            <TableCell align="right">{t('sales.customerBuyLists.held')}</TableCell>
            <TableCell>{t('common.labels.status')}</TableCell>
            <TableCell>{t('common.labels.notes')}</TableCell>
            <TableCell />
          </TableRow>
        </TableHead>
        <TableBody>
          {items.map((i) => {
            const open = i.status === 'Active' || i.status === 'PartiallyMatched';
            return (
              <TableRow key={i.id} hover>
                {showCustomer && (
                  <TableCell>
                    {onCustomer ? (
                      <Button size="small" sx={{ textTransform: 'none', p: 0, minWidth: 0 }} onClick={() => onCustomer(i.customerId)}>
                        {i.customerName}
                      </Button>
                    ) : (
                      i.customerName
                    )}
                  </TableCell>
                )}
                <TableCell>
                  <Stack direction="row" spacing={1} alignItems="center">
                    {i.imageUri && (
                      <Box sx={{ width: 32, flexShrink: 0 }}>
                        <CardImage src={i.imageUri} alt={i.name} />
                      </Box>
                    )}
                    <Box>
                      <Typography variant="body2">{i.name}</Typography>
                      <Typography variant="caption" color="text.secondary">
                        {[
                          i.priority !== 'Normal' ? t(`buyList.priority.${i.priority}`) : null,
                          multiSite ? (i.siteName ?? t('sales.customerBuyLists.anySite')) : null,
                        ]
                          .filter(Boolean)
                          .join(' · ')}
                      </Typography>
                      {i.addedAtKiosk && <Chip size="small" variant="outlined" label={t('sales.customerBuyLists.addedAtKiosk')} />}
                    </Box>
                  </Stack>
                </TableCell>
                <TableCell>
                  <Typography variant="caption">{conditionsText(t, i, (v) => fmt.money(v))}</Typography>
                </TableCell>
                <TableCell align="right">
                  {t('sales.customerBuyLists.hadOf', { had: i.fulfilledQuantity, wanted: i.desiredQuantity })}
                </TableCell>
                <TableCell align="right">{i.heldQuantity > 0 ? fmt.number(i.heldQuantity) : '—'}</TableCell>
                <TableCell>
                  <Stack direction="row" spacing={0.5} alignItems="center">
                    <Chip size="small" variant="outlined" color={statusColor(i.status)} label={t(`sales.customerBuyLists.status.${i.status}`)} />
                    {i.expired && <Chip size="small" color="warning" label={t('sales.customerBuyLists.lapsed')} />}
                  </Stack>
                  {i.expiresAt && !i.expired && open && (
                    <Typography variant="caption" color="text.secondary" sx={{ display: 'block' }}>
                      {t('sales.customerBuyLists.until', { when: fmt.date(i.expiresAt) })}
                    </Typography>
                  )}
                </TableCell>
                <TableCell>
                  <Typography variant="caption">{i.notes}</Typography>
                  {i.customerNote && (
                    <Typography variant="caption" component="div">
                      {t('sales.customerBuyLists.customerNote', { note: i.customerNote })}
                    </Typography>
                  )}
                </TableCell>
                <TableCell align="right" sx={{ whiteSpace: 'nowrap' }}>
                  {open && (
                    <Tooltip title={t('sales.customerBuyLists.inStock')}>
                      <IconButton size="small" aria-label={t('sales.customerBuyLists.inStock')} onClick={() => onStock(i)}>
                        <InventoryIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                  )}
                  {canManage && (
                    <>
                      <Tooltip title={t('common.actions.edit')}>
                        <IconButton size="small" aria-label={t('common.actions.edit')} onClick={() => onEdit(i)}>
                          <EditIcon fontSize="small" />
                        </IconButton>
                      </Tooltip>
                      <Tooltip title={t('common.actions.remove')}>
                        <IconButton size="small" aria-label={t('common.actions.remove')} onClick={() => onRemove(i)}>
                          <DeleteIcon fontSize="small" />
                        </IconButton>
                      </Tooltip>
                    </>
                  )}
                </TableCell>
              </TableRow>
            );
          })}
        </TableBody>
      </Table>
    </Paper>
  );
}

/** Edit what a request takes, how many, until when; or stop looking (and pick it up again). */
export function CustomerBuyListItemDialog({ item, onClose }: { item: CustomerBuyListItemDto | null; onClose: () => void }) {
  return item ? <ItemEditor key={item.id} item={item} onClose={onClose} /> : null;
}

function ItemEditor({ item, onClose }: { item: CustomerBuyListItemDto; onClose: () => void }) {
  const { t } = useTranslation();
  const { sites, multiSite } = useSite();
  const refresh = useRefreshHolds();
  const [desired, setDesired] = useState(item.desiredQuantity);
  const [spec, setSpec] = useState<CustomerBuyListMatchSpecificity>(item.matchSpecificity);
  const [finish, setFinish] = useState<CustomerBuyListFinish>(item.finish);
  const [includeSlabs, setIncludeSlabs] = useState(item.includeSlabs);
  const [minCondition, setMinCondition] = useState(item.minCondition ?? '');
  const [maxPrice, setMaxPrice] = useState(item.maxPrice != null ? String(item.maxPrice) : '');
  const [priority, setPriority] = useState<BuyListPriority>(item.priority);
  const [notes, setNotes] = useState(item.notes ?? '');
  const [expires, setExpires] = useState(dateInput(item.expiresAt));
  const [siteId, setSiteId] = useState<number | null>(item.siteId ?? null);
  const [cancelled, setCancelled] = useState(item.status === 'Cancelled');
  const save = useMutation({
    mutationFn: () =>
      api.customerBuyListUpdate(item.id, {
        siteId,
        matchSpecificity: spec,
        finish,
        includeSlabs,
        minCondition: minCondition || null,
        maxPrice: maxPrice === '' ? null : Number(maxPrice),
        priority,
        desiredQuantity: desired,
        notes: notes.trim() || null,
        expiresAt: endOfDay(expires),
        cancelled,
      }),
    onSuccess: () => {
      refresh();
      onClose();
    },
  });
  const badPrice = maxPrice !== '' && !(Number(maxPrice) >= 0);

  return (
    <Dialog open onClose={onClose} maxWidth="sm" fullWidth>
      <DialogTitle>{t('sales.customerBuyLists.edit.title', { name: item.name, customer: item.customerName })}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <TextField
            type="number"
            label={t('sales.customerBuyLists.wanted')}
            value={desired}
            onChange={(e) => setDesired(Math.max(1, Math.floor(Number(e.target.value) || 1)))}
            helperText={t('sales.customerBuyLists.edit.wantedHint', { had: item.fulfilledQuantity, held: item.heldQuantity })}
          />
          <SelectField
            label={t('sales.customerBuyLists.edit.printing')}
            value={spec}
            onChange={(e) => setSpec(e.target.value as CustomerBuyListMatchSpecificity)}
          >
            <MenuItem value="AnyPrinting">{t('sales.customerBuyLists.anyPrinting')}</MenuItem>
            {item.setCode && (
              <MenuItem value="ExactPrinting">
                {t('sales.customerBuyLists.exact', { set: item.setCode.toUpperCase(), number: item.collectorNumber ?? '' })}
              </MenuItem>
            )}
          </SelectField>
          <Stack direction="row" spacing={2}>
            <SelectField
              label={t('sales.customerBuyLists.edit.finish')}
              value={finish}
              onChange={(e) => setFinish(e.target.value as CustomerBuyListFinish)}
              sx={{ flex: 1 }}
            >
              {FINISHES.map((f) => (
                <MenuItem key={f} value={f}>
                  {t(`sales.customerBuyLists.finish.${f}`)}
                </MenuItem>
              ))}
            </SelectField>
            <SelectField
              label={t('sales.customerBuyLists.edit.minCondition')}
              value={minCondition}
              onChange={(e) => setMinCondition(String(e.target.value))}
              sx={{ flex: 1 }}
            >
              <MenuItem value="">{t('sales.customerBuyLists.edit.anyCondition')}</MenuItem>
              {CONDITIONS.map((c) => (
                <MenuItem key={c} value={c}>
                  {t('sales.customerBuyLists.minCondition', { condition: t(`common.conditions.${c}`) })}
                </MenuItem>
              ))}
            </SelectField>
          </Stack>
          <IncludeSlabsCheckbox checked={includeSlabs} onChange={setIncludeSlabs} helperText={t('slabs.wanted.customerHelp')} />
          <Stack direction="row" spacing={2}>
            <TextField
              type="number"
              label={t('sales.customerBuyLists.edit.maxPrice')}
              value={maxPrice}
              onChange={(e) => setMaxPrice(e.target.value)}
              error={badPrice}
              helperText={t('sales.customerBuyLists.edit.maxPriceHint')}
              slotProps={{ input: { startAdornment: <InputAdornment position="start">$</InputAdornment> } }}
              sx={{ flex: 1 }}
            />
            <SelectField
              label={t('buyList.edit.priority')}
              value={priority}
              onChange={(e) => setPriority(e.target.value as BuyListPriority)}
              sx={{ flex: 1 }}
            >
              {PRIORITIES.map((p) => (
                <MenuItem key={p} value={p}>
                  {t(`buyList.priority.${p}`)}
                </MenuItem>
              ))}
            </SelectField>
          </Stack>
          {multiSite && (
            <SelectField
              label={t('sales.customerBuyLists.edit.site')}
              value={siteId ?? 'any'}
              onChange={(e) => setSiteId(e.target.value === 'any' ? null : Number(e.target.value))}
            >
              <MenuItem value="any">{t('sales.customerBuyLists.anySite')}</MenuItem>
              {sites.map((s) => (
                <MenuItem key={s.id} value={s.id}>
                  {s.name}
                </MenuItem>
              ))}
            </SelectField>
          )}
          <TextField
            type="date"
            label={t('sales.customerBuyLists.edit.expires')}
            value={expires}
            onChange={(e) => setExpires(e.target.value)}
            helperText={t('sales.customerBuyLists.edit.expiresHint')}
            slotProps={{ inputLabel: { shrink: true } }}
          />
          {item.customerNote && (
            <Typography variant="body2">{t('sales.customerBuyLists.customerNote', { note: item.customerNote })}</Typography>
          )}
          <TextField label={t('common.labels.notes')} value={notes} onChange={(e) => setNotes(e.target.value)} multiline minRows={2} />
          <FormControlLabel
            control={<Checkbox checked={cancelled} onChange={(e) => setCancelled(e.target.checked)} />}
            label={t('sales.customerBuyLists.edit.cancelled')}
          />
          {save.isError && <Alert severity="error">{(save.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={save.isPending || badPrice} onClick={() => save.mutate()}>
          {t('common.actions.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/** Take a request off the list: it goes (or, with history, is closed as cancelled) and its holds are let go. */
export function RemoveItemDialog({ item, onClose }: { item: CustomerBuyListItemDto | null; onClose: () => void }) {
  const { t } = useTranslation();
  const refresh = useRefreshHolds();
  const remove = useMutation({
    mutationFn: (id: number) => api.customerBuyListDelete(id),
    onSuccess: () => {
      refresh();
      onClose();
    },
  });
  return (
    <Dialog open={!!item} onClose={onClose} maxWidth="xs" fullWidth>
      <DialogTitle>{t('sales.customerBuyLists.remove.title')}</DialogTitle>
      <DialogContent>
        <DialogContentText>
          {item && t('sales.customerBuyLists.remove.body', { name: item.name, customer: item.customerName })}
          {item && item.heldQuantity > 0 && ` ${t('sales.customerBuyLists.remove.holds', { count: item.heldQuantity })}`}
        </DialogContentText>
        {remove.isError && (
          <Alert severity="error" sx={{ mt: 2 }}>
            {(remove.error as Error).message}
          </Alert>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button color="error" variant="contained" disabled={remove.isPending} onClick={() => item && remove.mutate(item.id)}>
          {t('common.actions.remove')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/** Paste a decklist-style list ("4 Lightning Bolt", "1 Sol Ring (C21) 263") onto a customer's buy list. */
export function CustomerBuyListBulkDialog({
  customerId,
  customerName,
  open,
  defaultGame,
  onClose,
}: {
  customerId: number;
  customerName: string;
  open: boolean;
  defaultGame?: string;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const { siteId: pickedSite, multiSite, sites } = useSite();
  const refresh = useRefreshHolds();
  const [game, setGame] = useState(defaultGame ?? 'Mtg');
  const [text, setText] = useState('');
  const [finish, setFinish] = useState<CustomerBuyListFinish>('Any');
  const [includeSlabs, setIncludeSlabs] = useState(false);
  const [priority, setPriority] = useState<BuyListPriority>('Normal');
  const [siteId, setSiteId] = useState<number | null>(null);
  const [result, setResult] = useState<CustomerBuyListBulkResultDto | null>(null);
  const run = useMutation({
    mutationFn: () => api.customerBuyListBulk({ customerId, game, siteId, text, finish, includeSlabs, priority }),
    onSuccess: (r) => {
      refresh();
      setResult(r);
      if (r.unresolved.length === 0) setText('');
      else setText(r.unresolved.join('\n'));
    },
  });
  const close = () => {
    setResult(null);
    setText('');
    onClose();
  };
  return (
    <Dialog open={open} onClose={close} maxWidth="sm" fullWidth>
      <DialogTitle>{t('sales.customerBuyLists.bulk.title', { customer: customerName })}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <GameSelector label={t('common.labels.game')} value={game} onChange={setGame} />
          <TextField
            label={t('sales.customerBuyLists.bulk.text')}
            placeholder={t('sales.customerBuyLists.bulk.placeholder')}
            helperText={t('sales.customerBuyLists.bulk.hint')}
            value={text}
            onChange={(e) => setText(e.target.value)}
            multiline
            minRows={8}
          />
          <Stack direction="row" spacing={2}>
            <SelectField
              label={t('sales.customerBuyLists.edit.finish')}
              value={finish}
              onChange={(e) => setFinish(e.target.value as CustomerBuyListFinish)}
              sx={{ flex: 1 }}
            >
              {FINISHES.map((f) => (
                <MenuItem key={f} value={f}>
                  {t(`sales.customerBuyLists.finish.${f}`)}
                </MenuItem>
              ))}
            </SelectField>
            <SelectField
              label={t('buyList.edit.priority')}
              value={priority}
              onChange={(e) => setPriority(e.target.value as BuyListPriority)}
              sx={{ flex: 1 }}
            >
              {PRIORITIES.map((p) => (
                <MenuItem key={p} value={p}>
                  {t(`buyList.priority.${p}`)}
                </MenuItem>
              ))}
            </SelectField>
            {multiSite && (
              <SelectField
                label={t('sales.customerBuyLists.edit.site')}
                value={siteId ?? 'any'}
                onChange={(e) => setSiteId(e.target.value === 'any' ? null : Number(e.target.value))}
                sx={{ flex: 1 }}
              >
                <MenuItem value="any">{t('sales.customerBuyLists.anySite')}</MenuItem>
                {sites.map((s) => (
                  <MenuItem key={s.id} value={s.id}>
                    {s.name}
                    {s.id === pickedSite ? ' ★' : ''}
                  </MenuItem>
                ))}
              </SelectField>
            )}
          </Stack>
          <IncludeSlabsCheckbox checked={includeSlabs} onChange={setIncludeSlabs} />
          {result && (
            <Alert severity={result.unresolved.length > 0 ? 'warning' : 'success'}>
              {t('sales.customerBuyLists.bulk.result', { added: result.added, merged: result.merged })}
              {result.unresolved.length > 0 && ` ${t('sales.customerBuyLists.bulk.unresolved', { count: result.unresolved.length })}`}
            </Alert>
          )}
          {run.isError && <Alert severity="error">{(run.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={close}>{t('common.actions.close')}</Button>
        <Button variant="contained" disabled={!text.trim() || run.isPending} onClick={() => run.mutate()}>
          {t('sales.customerBuyLists.bulk.add')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/** Copies already in stock that a request would take: hold the ticked ones for the customer right away. */
export function InStockDialog({ item, onClose }: { item: CustomerBuyListItemDto | null; onClose: () => void }) {
  return item ? <InStock key={item.id} item={item} onClose={onClose} /> : null;
}

function InStock({ item, onClose }: { item: CustomerBuyListItemDto; onClose: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { can } = usePermissions();
  const { multiSite } = useSite();
  const refresh = useRefreshHolds();
  const stock = useQuery({ queryKey: ['customer-buy-list-stock', item.id], queryFn: () => api.customerBuyListStock(item.id) });
  const [unticked, setUnticked] = useState<number[]>([]);
  const lots = (stock.data ?? []).filter((s) => !unticked.includes(s.lotId)).map((s) => s.lotId);
  const hold = useMutation({
    mutationFn: () => api.customerBuyListHoldStock(item.id, lots),
    onSuccess: () => {
      refresh();
      onClose();
    },
  });
  const stillWanted = Math.max(0, item.desiredQuantity - item.fulfilledQuantity - item.heldQuantity);
  return (
    <Dialog open onClose={onClose} maxWidth="md" fullWidth>
      <DialogTitle>{t('sales.customerBuyLists.stock.title', { name: item.name, customer: item.customerName })}</DialogTitle>
      <DialogContent>
        <DialogContentText sx={{ mb: 2 }}>{t('sales.customerBuyLists.stock.hint', { count: stillWanted })}</DialogContentText>
        {stock.isLoading ? (
          <CircularProgress />
        ) : (stock.data ?? []).length === 0 ? (
          <Typography color="text.secondary">{t('sales.customerBuyLists.stock.none')}</Typography>
        ) : (
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell padding="checkbox" />
                <TableCell>{t('common.labels.name')}</TableCell>
                <TableCell>{t('common.labels.condition')}</TableCell>
                <TableCell>{t('common.labels.location')}</TableCell>
                <TableCell align="right">{t('sales.customerBuyLists.stock.free')}</TableCell>
                <TableCell align="right">{t('common.labels.price')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {stock.data!.map((s) => (
                <TableRow key={s.lotId}>
                  <TableCell padding="checkbox">
                    <Checkbox
                      size="small"
                      checked={!unticked.includes(s.lotId)}
                      onChange={() => setUnticked((u) => (u.includes(s.lotId) ? u.filter((x) => x !== s.lotId) : [...u, s.lotId]))}
                    />
                  </TableCell>
                  <TableCell>
                    {s.name}
                    <Typography variant="caption" color="text.secondary" sx={{ display: 'block' }}>
                      {[s.setCode?.toUpperCase(), s.collectorNumber ? `#${s.collectorNumber}` : null, s.isFoil ? t('common.labels.foil') : null]
                        .filter(Boolean)
                        .join(' ')}
                    </Typography>
                  </TableCell>
                  <TableCell>{s.condition ? t(`common.conditions.${s.condition}`, { defaultValue: s.condition }) : '—'}</TableCell>
                  <TableCell>{[multiSite ? s.siteName : null, s.locationName].filter(Boolean).join(' · ') || '—'}</TableCell>
                  <TableCell align="right">{fmt.number(s.freeCopies)}</TableCell>
                  <TableCell align="right">{s.price ? fmt.money(s.price) : '—'}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
        {hold.isError && (
          <Alert severity="error" sx={{ mt: 2 }}>
            {(hold.error as Error).message}
          </Alert>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.close')}</Button>
        {can('sales.holds.manage') && (
          <Button
            variant="contained"
            disabled={hold.isPending || lots.length === 0 || stillWanted === 0}
            onClick={() => hold.mutate()}
          >
            {t('sales.customerBuyLists.stock.hold')}
          </Button>
        )}
      </DialogActions>
    </Dialog>
  );
}
