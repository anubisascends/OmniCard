import { useDeferredValue, useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useNavigate } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import {
  Alert,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,
  LinearProgress,
  List,
  ListItemButton,
  ListItemText,
  MenuItem,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from '@mui/material';
import DeleteIcon from '@mui/icons-material/Delete';
import { api } from '../../../api/client';
import type { StockTransferDto, TransferSiteDto, TransferStockDto } from '../../../api/types';
import { useSite } from '../../../context/SiteContext';
import { useFormatters } from '../../../i18n/format';
import { useIsPhone } from '../../../lib/responsive';
import { parseCount } from '../../../lib/transferModel';
import { SelectField } from '../../SelectField';
import { usePrintingText, useTransferSites } from './transferParts';

/** A lot on the transfer being written. */
interface Line {
  lotId: number;
  name: string;
  detail: string;
  location?: string | null;
  available: number;
  listed: number;
  quantity: string;
  slab: boolean;
}

/**
 * Makes a transfer, or changes one that hasn't been sent (`transfer`). `lotIds`: what was picked on Collection or
 * Inventory. A new transfer opens on Inventory ▸ Transfers, where it's dispatched. Mount it only while it's open.
 */
export function TransferDialog({ transfer, lotIds, onClose, onSaved }: {
  transfer?: StockTransferDto;
  lotIds?: number[];
  onClose: () => void;
  onSaved?: () => void;
}) {
  const { t } = useTranslation();
  const sites = useTransferSites();
  const picked = useQuery({
    queryKey: ['transfer-picked', lotIds],
    queryFn: () => api.transferStockOf(lotIds!),
    enabled: !!lotIds?.length,
    gcTime: 0,
    staleTime: Infinity,
  });
  const phone = useIsPhone();
  const error = sites.error ?? picked.error;
  const ready = sites.data && (!lotIds?.length || picked.data);
  return (
    <Dialog open onClose={onClose} maxWidth="md" fullWidth fullScreen={phone}>
      <DialogTitle>
        {transfer ? t('inventory.transfers.dialog.editTitle', { number: transfer.transferNumber }) : t('inventory.transfers.dialog.newTitle')}
      </DialogTitle>
      {ready ? (
        <TransferForm transfer={transfer} sites={sites.data} picked={picked.data ?? []} onClose={onClose} onSaved={onSaved} />
      ) : (
        <>
          <DialogContent>{error ? <Alert severity="error">{error.message}</Alert> : <LinearProgress />}</DialogContent>
          <DialogActions>
            <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
          </DialogActions>
        </>
      )}
    </Dialog>
  );
}

function TransferForm({ transfer, sites, picked, onClose, onSaved }: {
  transfer?: StockTransferDto;
  sites: TransferSiteDto[];
  picked: TransferStockDto[];
  onClose: () => void;
  onSaved?: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const printing = usePrintingText();
  const navigate = useNavigate();
  const qc = useQueryClient();
  const { siteId } = useSite();

  const toLine = (s: TransferStockDto, quantity: number): Line => ({
    lotId: s.lotId,
    name: s.name,
    detail: printing(s),
    location: s.location,
    available: s.available,
    listed: s.listed,
    quantity: String(quantity),
    slab: !!s.slabLabel,
  });
  const linesAt = (site: number | string) => picked.filter((p) => p.siteId === site).map((p) => toLine(p, Math.max(1, p.available)));

  const writable = sites.filter((s) => s.canWrite);
  const here = siteId ?? (writable.length === 1 ? writable[0].id : undefined);
  const firstFrom: number | '' = transfer?.fromSiteId ?? picked.at(0)?.siteId ?? (writable.some((s) => s.id === here) ? here! : '');
  const others = (id: number | '') => sites.filter((s) => s.id !== id);
  const [isRequest, setIsRequest] = useState(transfer?.isRequest ?? false);
  const [from, setFrom] = useState<number | ''>(firstFrom);
  const [to, setTo] = useState<number | ''>(transfer?.toSiteId ?? (firstFrom !== '' && others(firstFrom).length === 1 ? others(firstFrom)[0].id : ''));
  const [carrier, setCarrier] = useState(transfer?.carrierOrCourier ?? '');
  const [tracking, setTracking] = useState(transfer?.trackingNumber ?? '');
  const [notes, setNotes] = useState(transfer?.notes ?? '');
  const [lines, setLines] = useState<Line[]>(
    transfer
      ? transfer.items.map((i) => ({
          lotId: i.sourceLotId,
          name: i.productName,
          detail: printing(i),
          location: i.fromLocation,
          available: i.available ?? 0,
          listed: i.listed ?? 0,
          quantity: String(i.quantityRequested),
          slab: !!i.slabLabel,
        }))
      : linesAt(firstFrom),
  );

  const changeKind = (request: boolean) => {
    setIsRequest(request);
    // Asking and sending are the same trip seen from the other end.
    setFrom(request ? '' : (here ?? ''));
    setTo(request ? (here ?? '') : '');
    setLines(request ? [] : linesAt(here ?? ''));
  };
  const changeFrom = (id: number) => {
    setFrom(id);
    setLines(linesAt(id));
  };
  const add = (s: TransferStockDto) =>
    setLines((now) => {
      const at = now.findIndex((l) => l.lotId === s.lotId);
      if (at < 0) return [...now, toLine(s, 1)];
      if (now[at].slab) return now;
      return now.map((l, i) => (i === at ? { ...l, quantity: String((parseCount(l.quantity) ?? 0) + 1) } : l));
    });
  const change = (lotId: number, quantity: string) => setLines((now) => now.map((l) => (l.lotId === lotId ? { ...l, quantity } : l)));

  const save = useMutation({
    mutationFn: () => {
      const items = lines.map((l) => ({ lotId: l.lotId, quantity: parseCount(l.quantity) ?? 0 }));
      const details = { carrierOrCourier: carrier.trim() || null, trackingNumber: tracking.trim() || null, notes: notes.trim() || null };
      return transfer
        ? api.updateTransfer(transfer.id, { ...details, items, revision: transfer.revision })
        : api.createTransfer({ ...details, items, isRequest, fromSiteId: Number(from), toSiteId: Number(to) });
    },
    onSuccess: (saved) => {
      qc.setQueryData(['stock-transfer', saved.id], saved);
      qc.invalidateQueries({ queryKey: ['stock-transfers'] });
      onSaved?.();
      onClose();
      if (!transfer) navigate(`/inventory/transfers?transfer=${saved.id}`);
    },
    onError: () => {
      if (transfer) qc.invalidateQueries({ queryKey: ['stock-transfer', transfer.id] });
    },
  });

  const bad = (l: Line) => {
    const n = parseCount(l.quantity);
    return n == null || n < 1 || n > l.available;
  };
  const same = from !== '' && from === to;
  const leftOut = picked.filter((p) => p.siteId !== from).length;
  const fromChoices = isRequest ? sites.filter((s) => s.canRead) : writable;
  const toChoices = isRequest ? writable : sites;
  const site = (label: string, value: number | '', choices: TransferSiteDto[], onChange: (id: number) => void) => (
    <SelectField size="small" fullWidth required label={label} value={value} disabled={!!transfer} error={same} onChange={(e) => onChange(Number(e.target.value))}>
      {(transfer ? sites : choices).map((s) => (
        <MenuItem key={s.id} value={s.id}>
          {s.name}
        </MenuItem>
      ))}
    </SelectField>
  );

  return (
    <>
      <DialogContent dividers>
        <Stack spacing={2}>
          {!transfer && picked.length === 0 && (
            <ToggleButtonGroup size="small" exclusive color="primary" value={isRequest} onChange={(_, v: boolean | null) => v != null && changeKind(v)}>
              <ToggleButton value={false}>{t('inventory.transfers.dialog.send')}</ToggleButton>
              <ToggleButton value={true}>{t('inventory.transfers.dialog.request')}</ToggleButton>
            </ToggleButtonGroup>
          )}
          <Typography variant="body2" color="text.secondary">
            {t(isRequest ? 'inventory.transfers.dialog.requestHelp' : 'inventory.transfers.dialog.sendHelp')}
          </Typography>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
            {site(t('inventory.transfers.dialog.from'), from, fromChoices, changeFrom)}
            {site(t('inventory.transfers.dialog.to'), to, toChoices, setTo)}
          </Stack>
          {same && <Alert severity="warning">{t('inventory.transfers.dialog.sameSite')}</Alert>}
          {leftOut > 0 && <Alert severity="info">{t('inventory.transfers.dialog.leftOut', { count: leftOut })}</Alert>}
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
            <TextField size="small" fullWidth label={t('inventory.transfers.carrier')} value={carrier} onChange={(e) => setCarrier(e.target.value)} />
            <TextField size="small" fullWidth label={t('inventory.transfers.tracking')} value={tracking} onChange={(e) => setTracking(e.target.value)} />
          </Stack>
          <TextField size="small" fullWidth multiline label={t('inventory.transfers.notes')} value={notes} onChange={(e) => setNotes(e.target.value)} />
          {from !== '' && <StockSearch siteId={from} onAdd={add} />}
          {lines.length === 0 ? (
            <Typography color="text.secondary">{t('inventory.transfers.dialog.noItems')}</Typography>
          ) : (
            <Table size="small">
              <TableHead>
                <TableRow>
                  <TableCell>{t('inventory.transfers.columns.item')}</TableCell>
                  <TableCell align="right">{t('inventory.transfers.columns.available')}</TableCell>
                  <TableCell>{t('inventory.transfers.columns.quantity')}</TableCell>
                  <TableCell />
                </TableRow>
              </TableHead>
              <TableBody>
                {lines.map((l) => (
                  <TableRow key={l.lotId}>
                    <TableCell>
                      {l.name}
                      <Typography variant="caption" color="text.secondary" component="div">
                        {[l.detail, l.location].filter(Boolean).join(' · ')}
                      </Typography>
                      {l.listed > 0 && (
                        <Typography variant="caption" color="warning.main" component="div">
                          {t('inventory.transfers.listed', { count: l.listed })}
                        </Typography>
                      )}
                    </TableCell>
                    <TableCell align="right">{fmt.number(l.available)}</TableCell>
                    <TableCell>
                      <TextField
                        size="small"
                        value={l.quantity}
                        disabled={l.slab}
                        error={bad(l)}
                        onChange={(e) => change(l.lotId, e.target.value)}
                        sx={{ width: 90 }}
                        slotProps={{ htmlInput: { inputMode: 'numeric', 'aria-label': t('inventory.transfers.quantityOf', { name: l.name }) } }}
                      />
                    </TableCell>
                    <TableCell align="right" padding="none">
                      <IconButton
                        size="small"
                        aria-label={t('inventory.transfers.dialog.remove', { name: l.name })}
                        onClick={() => setLines((now) => now.filter((x) => x.lotId !== l.lotId))}
                      >
                        <DeleteIcon fontSize="small" />
                      </IconButton>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
          {save.error && <Alert severity="error">{save.error.message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={save.isPending || from === '' || to === '' || same || lines.some(bad)} onClick={() => save.mutate()}>
          {t(transfer ? 'common.actions.save' : 'inventory.transfers.dialog.create')}
        </Button>
      </DialogActions>
    </>
  );
}

/** Finds the sending site's stock by name, number or set; a scanned barcode or card code (ending in Enter) adds a copy at once. */
function StockSearch({ siteId, onAdd }: { siteId: number; onAdd: (s: TransferStockDto) => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const printing = usePrintingText();
  const [text, setText] = useState('');
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null);
  const q = useDeferredValue(text.trim());
  const found = useQuery({
    queryKey: ['transfer-stock', siteId, q],
    queryFn: () => api.transferStock({ siteId, q }),
    enabled: q.length >= 2,
  });
  useEffect(() => setMessage(null), [siteId]);

  const added = (s: TransferStockDto) => {
    onAdd(s);
    setMessage({ ok: true, text: t('inventory.transfers.dialog.added', { name: s.name }) });
  };
  const scan = useMutation({
    mutationFn: (code: string) => api.transferStock({ siteId, code }),
    onSuccess: (stock, code) => {
      if (stock.length === 0) {
        // Not a code: the search below the box shows what the words found.
        if (!found.data?.length) setMessage({ ok: false, text: t('inventory.transfers.dialog.notFound', { code }) });
        return;
      }
      added(stock.find((s) => s.available > 0) ?? stock[0]);
      setText('');
    },
  });

  return (
    <Stack spacing={1}>
      <TextField
        size="small"
        fullWidth
        label={t('inventory.transfers.dialog.search')}
        helperText={t('inventory.transfers.dialog.searchHelp')}
        value={text}
        onChange={(e) => {
          setText(e.target.value);
          setMessage(null);
        }}
        onKeyDown={(e) => {
          if (e.key !== 'Enter' || !text.trim()) return;
          e.preventDefault();
          scan.mutate(text.trim());
        }}
        slotProps={{ htmlInput: { autoComplete: 'off', spellCheck: false } }}
      />
      {message && <Alert severity={message.ok ? 'success' : 'warning'}>{message.text}</Alert>}
      {(scan.error ?? found.error) && <Alert severity="error">{(scan.error ?? found.error)!.message}</Alert>}
      {q.length >= 2 && found.data && (
        <List dense disablePadding aria-label={t('inventory.transfers.dialog.results')} sx={{ maxHeight: 220, overflowY: 'auto' }}>
          {found.data.map((s) => (
            <ListItemButton key={s.lotId} disabled={s.available < 1} onClick={() => added(s)}>
              <ListItemText
                primary={s.name}
                secondary={[printing(s), s.location, t('inventory.transfers.dialog.canSend', { count: s.available, countText: fmt.number(s.available) })]
                  .filter(Boolean)
                  .join(' · ')}
              />
            </ListItemButton>
          ))}
          {found.data.length === 0 && (
            <Typography variant="body2" color="text.secondary">
              {t('inventory.transfers.dialog.noMatch')}
            </Typography>
          )}
        </List>
      )}
    </Stack>
  );
}
