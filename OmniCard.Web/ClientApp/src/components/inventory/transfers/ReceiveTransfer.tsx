import { useRef, useState, type FormEvent } from 'react';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import {
  Alert,
  Box,
  Button,
  InputAdornment,
  MenuItem,
  Paper,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import QrCodeScannerIcon from '@mui/icons-material/QrCodeScanner';
import { api } from '../../../api/client';
import type { StockTransferDto } from '../../../api/types';
import { useFormatters } from '../../../i18n/format';
import { useBarcodeWedge } from '../../../lib/barcodeWedge';
import { parseCount, receiveProblem, receiveTotals, scannedItem, type ReceiveEntries, type ReceiveEntry } from '../../../lib/transferModel';
import { LocationPickerField } from '../../LocationPickerField';
import { SelectField } from '../../SelectField';
import { usePrintingText } from './transferParts';

const REASONS = ['ShortShipped', 'DamagedInTransit'];

/**
 * Counts in a transfer that has arrived: scan or type what's there, say where each item goes, and explain what's
 * missing or extra. Save progress keeps the counts for later; Complete puts everything into stock. It keeps the revision
 * it was opened with, so someone else's counts are never overwritten unseen (`onReload` starts again from theirs).
 */
export function ReceiveTransfer({ transfer, onDone, onReload }: {
  transfer: StockTransferDto;
  onDone: (t: StockTransferDto, completed: boolean) => void;
  onReload: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const printing = usePrintingText();
  const [revision, setRevision] = useState(transfer.revision);
  const [entries, setEntries] = useState<ReceiveEntries>(() =>
    Object.fromEntries(
      transfer.items.map((i) => [
        i.id,
        {
          quantity: String(i.quantityReceived),
          locationId: i.toLocationId ?? null,
          reason: REASONS.includes(i.discrepancyReason) ? i.discrepancyReason : '',
          notes: i.discrepancyNotes ?? '',
        },
      ]),
    ),
  );
  // Scans can come faster than renders, so each is counted against the newest numbers.
  const latest = useRef(entries);
  const update = (next: ReceiveEntries) => {
    latest.current = next;
    setEntries(next);
  };
  const change = (id: number, over: Partial<ReceiveEntry>) => update({ ...latest.current, [id]: { ...latest.current[id], ...over } });

  const [code, setCode] = useState('');
  const [scanned, setScanned] = useState<{ ok: boolean; text: string } | null>(null);
  const [showProblems, setShowProblems] = useState(false);
  const items = transfer.items.filter((i) => i.quantityDispatched > 0);

  const scan = async (value: string) => {
    const wanted = value.trim();
    if (!wanted) return;
    try {
      const ids = await api.findInTransfer(transfer.id, wanted);
      const item = scannedItem(items, latest.current, ids);
      if (!item) {
        setScanned({ ok: false, text: t(ids.length ? 'inventory.transfers.receive.alreadyCounted' : 'inventory.transfers.receive.notOnTransfer', { code: wanted }) });
        return;
      }
      const count = (parseCount(latest.current[item.id].quantity) ?? 0) + 1;
      change(item.id, { quantity: String(count) });
      setScanned({
        ok: count <= item.quantityDispatched,
        text: t('inventory.transfers.receive.counted', { name: item.productName, counted: fmt.number(count), sent: fmt.number(item.quantityDispatched) }),
      });
    } catch (e) {
      setScanned({ ok: false, text: (e as Error).message });
    }
  };
  useBarcodeWedge((c) => void scan(c));
  const submitCode = (e: FormEvent) => {
    e.preventDefault();
    void scan(code);
    setCode('');
  };

  const send = useMutation({
    mutationFn: (complete: boolean) =>
      api.receiveTransfer(transfer.id, {
        revision,
        complete,
        lines: items.map((i) => {
          const e = entries[i.id];
          const quantity = parseCount(e.quantity) ?? 0;
          return {
            itemId: i.id,
            quantity,
            locationId: e.locationId,
            // The section belongs to the location it was saved with.
            section: e.locationId === i.toLocationId ? i.toSection : null,
            reason: quantity < i.quantityDispatched ? e.reason || null : null,
            notes: quantity !== i.quantityDispatched ? e.notes.trim() || null : null,
          };
        }),
      }),
    onSuccess: (saved, complete) => {
      setRevision(saved.revision);
      onDone(saved, complete);
    },
  });

  const totals = receiveTotals(items, entries);
  const problems = items.filter((i) => receiveProblem(i, entries[i.id]));
  const unreadable = items.some((i) => ['quantity', 'slab'].includes(receiveProblem(i, entries[i.id]) ?? ''));
  const stale = transfer.revision !== revision && !send.isPending;

  return (
    <Paper variant="outlined" sx={{ p: 2 }}>
      <Stack spacing={2}>
        <Typography variant="h6" component="h2">{t('inventory.transfers.receive.title')}</Typography>
        <Typography variant="body2" color="text.secondary">{t('inventory.transfers.receive.help')}</Typography>
        {stale && (
          <Alert severity="warning" action={<Button color="inherit" size="small" onClick={onReload}>{t('inventory.transfers.reload')}</Button>}>
            {t('inventory.transfers.receive.changed')}
          </Alert>
        )}
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} alignItems={{ sm: 'flex-start' }}>
          <Box component="form" onSubmit={submitCode} sx={{ flex: 1, maxWidth: 420 }}>
            <TextField
              size="small"
              fullWidth
              label={t('inventory.transfers.receive.scan')}
              value={code}
              onChange={(e) => setCode(e.target.value)}
              slotProps={{
                input: { startAdornment: <InputAdornment position="start"><QrCodeScannerIcon fontSize="small" /></InputAdornment> },
                htmlInput: { autoComplete: 'off', spellCheck: false },
              }}
            />
          </Box>
          <Button
            variant="outlined"
            onClick={() => update(Object.fromEntries(items.map((i) => [i.id, { ...latest.current[i.id], quantity: String(i.quantityDispatched) }])))}
          >
            {t('inventory.transfers.receive.countAll')}
          </Button>
        </Stack>
        {scanned && <Alert severity={scanned.ok ? 'success' : 'warning'}>{scanned.text}</Alert>}
        <LocationPickerField
          size="small"
          label={t('inventory.transfers.receive.allTo')}
          value={null}
          emptyText={t('inventory.transfers.receive.allToEmpty')}
          siteIds={[transfer.toSiteId]}
          departments={[...new Set(items.map((i) => i.department))]}
          cardGames={[...new Set(items.flatMap((i) => (i.game ? [i.game] : [])))]}
          onChange={(id) => update(Object.fromEntries(items.map((i) => [i.id, { ...latest.current[i.id], locationId: id }])))}
          sx={{ maxWidth: 420 }}
        />
        {items.map((i) => {
          const e = entries[i.id];
          const count = parseCount(e.quantity);
          const problem = showProblems ? receiveProblem(i, e) : null;
          return (
            <Paper key={i.id} variant="outlined" sx={{ p: 1.5 }} role="group" aria-label={i.productName}>
              <Stack direction={{ xs: 'column', md: 'row' }} spacing={1.5} alignItems={{ md: 'center' }}>
                <Box sx={{ flex: 1, minWidth: 0 }}>
                  <Typography>{i.productName}</Typography>
                  <Typography variant="caption" color="text.secondary">{printing(i)}</Typography>
                </Box>
                <TextField
                  size="small"
                  label={t('inventory.transfers.receive.received')}
                  value={e.quantity}
                  error={count == null || (!!i.slabLabel && count > 1)}
                  onChange={(ev) => change(i.id, { quantity: ev.target.value })}
                  sx={{ width: { md: 150 } }}
                  slotProps={{
                    htmlInput: { inputMode: 'numeric' },
                    input: { endAdornment: <InputAdornment position="end">{t('inventory.transfers.receive.of', { sent: fmt.number(i.quantityDispatched) })}</InputAdornment> },
                  }}
                />
                <LocationPickerField
                  size="small"
                  label={t('inventory.transfers.receive.location')}
                  value={e.locationId}
                  clearable
                  emptyText={t('inventory.transfers.receive.noLocation')}
                  siteIds={[transfer.toSiteId]}
                  departments={[i.department]}
                  cardGames={i.game ? [i.game] : undefined}
                  onChange={(id) => change(i.id, { locationId: id })}
                  sx={{ width: { md: 260 } }}
                />
              </Stack>
              {count != null && count !== i.quantityDispatched && (
                <Stack direction={{ xs: 'column', md: 'row' }} spacing={1.5} sx={{ mt: 1.5 }}>
                  {count < i.quantityDispatched ? (
                    <SelectField
                      size="small"
                      label={t('inventory.transfers.receive.reason')}
                      value={e.reason}
                      onChange={(ev) => change(i.id, { reason: String(ev.target.value ?? '') })}
                      sx={{ minWidth: 220 }}
                    >
                      {REASONS.map((r) => (
                        <MenuItem key={r} value={r}>{t(`inventory.transfers.reasons.${r}`)}</MenuItem>
                      ))}
                    </SelectField>
                  ) : (
                    <Typography variant="body2" color="warning.main" sx={{ alignSelf: 'center' }}>
                      {t('inventory.transfers.receive.extra', { count: count - i.quantityDispatched })}
                    </Typography>
                  )}
                  <TextField
                    size="small"
                    fullWidth
                    label={t('inventory.transfers.receive.notes')}
                    value={e.notes}
                    onChange={(ev) => change(i.id, { notes: ev.target.value })}
                  />
                </Stack>
              )}
              {problem && (
                <Typography variant="body2" color="error" sx={{ mt: 1 }}>{t(`inventory.transfers.receive.problems.${problem}`)}</Typography>
              )}
            </Paper>
          );
        })}
        <Typography variant="body2" aria-live="polite">
          {t('inventory.transfers.receive.total', { counted: fmt.number(totals.counted), sent: fmt.number(totals.sent) })}
          {totals.missing > 0 && ` · ${t('inventory.transfers.receive.missing', { count: totals.missing, countText: fmt.number(totals.missing) })}`}
          {totals.extra > 0 && ` · ${t('inventory.transfers.receive.extra', { count: totals.extra })}`}
        </Typography>
        {showProblems && problems.length === 0 && totals.missing > 0 && (
          <Alert severity="warning">{t('inventory.transfers.receive.shortageWarning', { count: totals.missing })}</Alert>
        )}
        {send.error && <Alert severity="error">{send.error.message}</Alert>}
        <Stack direction="row" spacing={1} justifyContent="flex-end" flexWrap="wrap" useFlexGap>
          <Button disabled={send.isPending || unreadable || stale} onClick={() => send.mutate(false)}>
            {t('inventory.transfers.receive.save')}
          </Button>
          <Button
            variant="contained"
            disabled={send.isPending || stale}
            onClick={() => {
              // A shortage writes stock off, so the first press shows what will happen and the second does it.
              const warned = showProblems;
              setShowProblems(true);
              if (problems.length === 0 && (totals.missing === 0 || warned)) send.mutate(true);
            }}
          >
            {t(showProblems && problems.length === 0 && totals.missing > 0 ? 'inventory.transfers.receive.completeShort' : 'inventory.transfers.receive.complete')}
          </Button>
        </Stack>
      </Stack>
    </Paper>
  );
}
