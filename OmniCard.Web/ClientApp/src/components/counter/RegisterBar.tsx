import { useEffect, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  InputAdornment,
  MenuItem,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableRow,
  TextField,
  Typography,
} from '@mui/material';
import LockOpenIcon from '@mui/icons-material/LockOpen';
import LockIcon from '@mui/icons-material/Lock';
import PointOfSaleIcon from '@mui/icons-material/PointOfSale';
import ReceiptLongIcon from '@mui/icons-material/ReceiptLong';
import SwapVertIcon from '@mui/icons-material/SwapVert';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { CashMovementType, RegisterShiftDto, RegisterShiftReportDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { usePermissions } from '../../context/usePermissions';
import { SelectField } from '../SelectField';

const money = { input: { startAdornment: <InputAdornment position="start">$</InputAdornment> } };
const parseMoney = (v: string) => {
  const n = Number(v);
  return v.trim() !== '' && Number.isFinite(n) && n >= 0 ? Math.round(n * 100) / 100 : null;
};

/**
 * The register strip on the Counter page: whether the site's register is open, and (with "Open and close the
 * register") open it with a float, record cash in or out, print an X report and close it with a blind count.
 */
export function RegisterBar({ siteId, canWriteSite }: { siteId: number; canWriteSite: boolean }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { can } = usePermissions();
  const canShift = can('sales.counter.shift') && canWriteSite;
  const shift = useQuery({ queryKey: ['register-shift', siteId], queryFn: () => api.counterShift(siteId), refetchInterval: 60_000 });
  const settings = useQuery({ queryKey: ['counter-settings'], queryFn: api.counterSettings });
  const required = settings.data?.sites.find((s) => s.siteId === siteId)?.requireShift ?? false;

  const [openDialog, setOpenDialog] = useState(false);
  const [cashDialog, setCashDialog] = useState(false);
  const [closeDialog, setCloseDialog] = useState(false);
  const [closed, setClosed] = useState<RegisterShiftReportDto | null>(null);

  const refresh = () => void qc.invalidateQueries({ queryKey: ['register-shift', siteId] });
  const current = shift.data;

  return (
    <>
      {current ? (
        <Paper variant="outlined" sx={{ px: 2, py: 1 }}>
          <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
            <LockOpenIcon color="success" fontSize="small" />
            <Typography sx={{ flexGrow: 1 }}>
              {t('counter.register.openSince', {
                time: fmt.dateTime(current.openedAt),
                name: current.openedByName,
                float: fmt.money(current.openingFloat),
              })}
              {current.sales > 0 && ` · ${t('counter.register.sales', { count: current.sales })}`}
            </Typography>
            {canShift && (
              <>
                <Button size="small" startIcon={<SwapVertIcon />} onClick={() => setCashDialog(true)}>
                  {t('counter.register.cash')}
                </Button>
                <Button
                  size="small"
                  startIcon={<ReceiptLongIcon />}
                  component="a"
                  href={api.counterShiftReportUrl(current.id)}
                  target="_blank"
                  rel="noopener"
                >
                  {t('counter.register.xReport')}
                </Button>
                <Button size="small" variant="outlined" startIcon={<LockIcon />} onClick={() => setCloseDialog(true)}>
                  {t('counter.register.close')}
                </Button>
              </>
            )}
          </Stack>
        </Paper>
      ) : (
        shift.isSuccess && (
          <Alert
            severity={required ? 'warning' : 'info'}
            icon={<PointOfSaleIcon />}
            action={
              canShift && (
                <Button color="inherit" size="small" onClick={() => setOpenDialog(true)}>
                  {t('counter.register.open')}
                </Button>
              )
            }
          >
            {required ? t('counter.register.closedRequired') : t('counter.register.closed')}
          </Alert>
        )
      )}

      {closed && (
        <Alert
          severity={closed.shift.overShort != null && closed.shift.overShort !== 0 ? 'warning' : 'success'}
          onClose={() => setClosed(null)}
          action={
            <Button
              color="inherit"
              size="small"
              startIcon={<ReceiptLongIcon />}
              component="a"
              href={api.counterShiftReportUrl(closed.shift.id)}
              target="_blank"
              rel="noopener"
            >
              {t('counter.register.zReport')}
            </Button>
          }
        >
          <ClosedSummary report={closed} />
        </Alert>
      )}

      <OpenRegisterDialog
        open={openDialog}
        onClose={() => setOpenDialog(false)}
        onOpen={async (float) => {
          await api.counterShiftOpen(siteId, float);
          setClosed(null);
          refresh();
        }}
      />
      {current && (
        <>
          <CashMovementDialog
            open={cashDialog}
            onClose={() => setCashDialog(false)}
            onSave={async (type, amount, reason) => {
              await api.counterShiftCash(current.id, type, amount, reason);
              refresh();
            }}
          />
          <CloseRegisterDialog
            open={closeDialog}
            shift={current}
            onClose={() => setCloseDialog(false)}
            onCloseRegister={async (counted, notes) => {
              const report = await api.counterShiftClose(current.id, counted, notes);
              setClosed(report);
              refresh();
              void qc.invalidateQueries({ queryKey: ['register-shifts'] });
              window.open(api.counterShiftReportUrl(report.shift.id), '_blank', 'noopener');
            }}
          />
        </>
      )}
    </>
  );
}

function ClosedSummary({ report }: { report: RegisterShiftReportDto }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const overShort = report.shift.overShort ?? 0;
  return (
    <>
      <Typography fontWeight={600}>
        {overShort === 0
          ? t('counter.register.balanced')
          : overShort > 0
            ? t('counter.register.over', { amount: fmt.money(overShort) })
            : t('counter.register.short', { amount: fmt.money(-overShort) })}
      </Typography>
      <Typography variant="body2">
        {t('counter.register.closedSummary', {
          expected: fmt.money(report.expectedCash ?? 0),
          counted: fmt.money(report.shift.countedCash ?? 0),
          net: fmt.money(report.netSales),
        })}
      </Typography>
    </>
  );
}

function useDialogState<T>(open: boolean, initial: T) {
  const [value, setValue] = useState(initial);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    if (open) {
      setValue(initial);
      setError(null);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);
  const run = async (action: () => Promise<void>, onDone: () => void) => {
    setBusy(true);
    setError(null);
    try {
      await action();
      onDone();
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };
  return { value, setValue, error, busy, run };
}

function OpenRegisterDialog({
  open,
  onClose,
  onOpen,
}: {
  open: boolean;
  onClose: () => void;
  onOpen: (float: number) => Promise<void>;
}) {
  const { t } = useTranslation();
  const s = useDialogState(open, '');
  const float = parseMoney(s.value);
  const submit = () => float != null && void s.run(() => onOpen(float), onClose);
  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>{t('counter.register.openTitle')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <TextField
            autoFocus
            type="number"
            label={t('counter.register.float')}
            helperText={t('counter.register.floatHint')}
            value={s.value}
            onChange={(e) => s.setValue(e.target.value)}
            onKeyDown={(e) => e.key === 'Enter' && (e.preventDefault(), submit())}
            slotProps={{ ...money, htmlInput: { min: 0, step: 0.01 } }}
          />
          {s.error && <Alert severity="error">{s.error}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={float == null || s.busy} onClick={submit}>
          {t('counter.register.open')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

function CashMovementDialog({
  open,
  onClose,
  onSave,
}: {
  open: boolean;
  onClose: () => void;
  onSave: (type: CashMovementType, amount: number, reason: string | null) => Promise<void>;
}) {
  const { t } = useTranslation();
  const s = useDialogState(open, { type: 'Payout' as CashMovementType, amount: '', reason: '' });
  const amount = parseMoney(s.value.amount);
  const valid = amount != null && amount > 0 && (s.value.type !== 'Payout' || s.value.reason.trim() !== '');
  const submit = () =>
    valid && void s.run(() => onSave(s.value.type, amount!, s.value.reason.trim() || null), onClose);
  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>{t('counter.register.cashTitle')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <SelectField
            label={t('counter.register.cashType')}
            value={s.value.type}
            onChange={(e) => s.setValue({ ...s.value, type: e.target.value as CashMovementType })}
          >
            <MenuItem value="Payout">{t('counter.register.types.Payout')}</MenuItem>
            <MenuItem value="Drop">{t('counter.register.types.Drop')}</MenuItem>
            <MenuItem value="PaidIn">{t('counter.register.types.PaidIn')}</MenuItem>
          </SelectField>
          <TextField
            autoFocus
            type="number"
            label={t('counter.register.amount')}
            value={s.value.amount}
            onChange={(e) => s.setValue({ ...s.value, amount: e.target.value })}
            slotProps={{ ...money, htmlInput: { min: 0, step: 0.01 } }}
          />
          <TextField
            label={t('counter.register.reason')}
            helperText={s.value.type === 'Payout' ? t('counter.register.reasonRequired') : undefined}
            value={s.value.reason}
            onChange={(e) => s.setValue({ ...s.value, reason: e.target.value })}
            onKeyDown={(e) => e.key === 'Enter' && (e.preventDefault(), submit())}
            slotProps={{ htmlInput: { maxLength: 200 } }}
          />
          {s.error && <Alert severity="error">{s.error}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={!valid || s.busy} onClick={submit}>
          {t('common.actions.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

function CloseRegisterDialog({
  open,
  shift,
  onClose,
  onCloseRegister,
}: {
  open: boolean;
  shift: RegisterShiftDto;
  onClose: () => void;
  onCloseRegister: (counted: number, notes: string | null) => Promise<void>;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const s = useDialogState(open, { counted: '', notes: '' });
  const counted = parseMoney(s.value.counted);
  const submit = () =>
    counted != null && void s.run(() => onCloseRegister(counted, s.value.notes.trim() || null), onClose);
  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>{t('counter.register.closeTitle')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <Box>
            <Table size="small">
              <TableBody>
                <TableRow>
                  <TableCell>{t('counter.register.opened')}</TableCell>
                  <TableCell align="right">
                    {fmt.dateTime(shift.openedAt)} · {shift.openedByName}
                  </TableCell>
                </TableRow>
                <TableRow>
                  <TableCell>{t('counter.register.float')}</TableCell>
                  <TableCell align="right">{fmt.money(shift.openingFloat)}</TableCell>
                </TableRow>
              </TableBody>
            </Table>
          </Box>
          <Typography variant="body2" color="text.secondary">
            {t('counter.register.countHint')}
          </Typography>
          <TextField
            autoFocus
            type="number"
            label={t('counter.register.counted')}
            value={s.value.counted}
            onChange={(e) => s.setValue({ ...s.value, counted: e.target.value })}
            slotProps={{ ...money, htmlInput: { min: 0, step: 0.01 } }}
          />
          <TextField
            label={t('counter.register.notes')}
            multiline
            minRows={2}
            value={s.value.notes}
            onChange={(e) => s.setValue({ ...s.value, notes: e.target.value })}
            slotProps={{ htmlInput: { maxLength: 500 } }}
          />
          {s.error && <Alert severity="error">{s.error}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={counted == null || s.busy} onClick={submit}>
          {t('counter.register.close')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
