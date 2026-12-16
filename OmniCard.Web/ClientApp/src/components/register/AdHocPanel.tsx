import { useEffect, useRef, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Alert, Box, Button, CircularProgress, IconButton, Stack, TextField, Typography } from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import RemoveIcon from '@mui/icons-material/Remove';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { CounterAdHocRequest } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { KeypadDisplay, TouchKeypad, touchSx } from './TouchKeypad';

/** Amounts a cashier rings up often, one tap each. */
const QUICK_AMOUNTS = [1, 5, 10, 20];
const MAX_QUANTITY = 999;
const MAX_NOTE = 80;

/** A note to start the panel with (e.g. a barcode nothing matched); `n` changes each time it is offered. */
export interface AdHocPrefill {
  note: string;
  n: number;
}

/**
 * Ring up something with no stock record: tap a department, type the price on the keypad (or a quick amount), set
 * how many and an optional note, then Add to ticket. The department stays picked for the next item.
 */
export function AdHocPanel({
  disabled,
  prefill,
  onAdd,
}: {
  disabled: boolean;
  prefill: AdHocPrefill | null;
  /** Adds the item; resolves once it's in the ticket (rejects when refused: the panel keeps what was typed). */
  onAdd: (request: CounterAdHocRequest) => Promise<void>;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const departments = useQuery({ queryKey: ['counter-departments'], queryFn: api.counterDepartments, staleTime: 60_000 });
  const [departmentId, setDepartmentId] = useState<number | null>(null);
  const [cents, setCents] = useState(0);
  const [quantity, setQuantity] = useState(1);
  const [note, setNote] = useState('');
  const [adding, setAdding] = useState(false);
  const panel = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (!prefill) return;
    setNote(prefill.note.slice(0, MAX_NOTE));
    panel.current?.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
  }, [prefill]);

  const list = departments.data ?? [];
  // A department archived since it was picked can't be used.
  const department = list.find((d) => d.id === departmentId) ?? null;
  const canAdd = !disabled && !adding && department != null && cents > 0;

  const add = async () => {
    if (!canAdd || !department) return;
    setAdding(true);
    try {
      await onAdd({ departmentId: department.id, unitPrice: cents / 100, quantity, note: note.trim() || null });
      setCents(0);
      setQuantity(1);
      setNote('');
    } catch {
      // The page shows why; what was typed stays.
    } finally {
      setAdding(false);
    }
  };

  const big = { minHeight: 48, minWidth: 48, ...touchSx };

  return (
    <Stack spacing={1.5} ref={panel}>
      <Typography variant="h6">{t('register.adHoc.title')}</Typography>
      {departments.isLoading && <CircularProgress size={24} />}
      {departments.isError && <Alert severity="error">{(departments.error as Error).message}</Alert>}
      {departments.data && list.length === 0 && <Alert severity="info">{t('register.adHoc.noDepartments')}</Alert>}

      <Box sx={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(130px, 1fr))', gap: 1 }}>
        {list.map((d) => {
          const picked = d.id === departmentId;
          return (
            <Button
              key={d.id}
              variant={picked ? 'contained' : 'outlined'}
              aria-pressed={picked}
              disabled={disabled}
              onClick={() => setDepartmentId(picked ? null : d.id)}
              sx={{
                minHeight: 64,
                flexDirection: 'column',
                lineHeight: 1.2,
                textTransform: 'none',
                fontWeight: 600,
                ...touchSx,
              }}
            >
              <span>{d.name}</span>
              {d.taxRatePercent != null && (
                <Typography variant="caption" component="span" sx={{ opacity: 0.8 }}>
                  {d.taxRatePercent === 0
                    ? t('register.adHoc.taxFree')
                    : t('register.adHoc.taxRate', { rate: fmt.number(d.taxRatePercent) })}
                </Typography>
              )}
            </Button>
          );
        })}
      </Box>

      <KeypadDisplay
        units={cents}
        mode="money"
        label={department ? t('register.adHoc.amountFor', { department: department.name }) : t('register.adHoc.pickDepartment')}
      />
      <Stack direction="row" spacing={1}>
        {QUICK_AMOUNTS.map((amount) => (
          <Button
            key={amount}
            variant="outlined"
            disabled={disabled}
            onClick={() => setCents(amount * 100)}
            sx={{ ...big, flex: 1 }}
          >
            {fmt.money(amount)}
          </Button>
        ))}
      </Stack>
      <TouchKeypad units={cents} onChange={setCents} mode="money" disabled={disabled} />

      <Stack direction="row" spacing={1} alignItems="center">
        <Typography sx={{ minWidth: 40 }}>{t('register.adHoc.quantity')}</Typography>
        <Stack direction="row" alignItems="center" sx={{ border: 1, borderColor: 'divider', borderRadius: 1 }}>
          <IconButton
            aria-label={t('register.ticket.less')}
            disabled={disabled || quantity <= 1}
            onClick={() => setQuantity((q) => Math.max(1, q - 1))}
            sx={big}
          >
            <RemoveIcon />
          </IconButton>
          <Typography sx={{ minWidth: 40, textAlign: 'center', fontSize: '1.15rem', fontWeight: 600 }}>
            {fmt.number(quantity)}
          </Typography>
          <IconButton
            aria-label={t('register.ticket.more')}
            disabled={disabled || quantity >= MAX_QUANTITY}
            onClick={() => setQuantity((q) => Math.min(MAX_QUANTITY, q + 1))}
            sx={big}
          >
            <AddIcon />
          </IconButton>
        </Stack>
        <TextField
          size="small"
          sx={{ flexGrow: 1 }}
          label={t('register.adHoc.note')}
          value={note}
          disabled={disabled}
          onChange={(e) => setNote(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === 'Enter') {
              e.preventDefault();
              void add();
            }
          }}
          slotProps={{ htmlInput: { maxLength: MAX_NOTE } }}
        />
      </Stack>

      <Stack direction="row" spacing={1}>
        <Button
          variant="text"
          color="inherit"
          disabled={disabled || (cents === 0 && quantity === 1 && !note)}
          onClick={() => {
            setCents(0);
            setQuantity(1);
            setNote('');
          }}
          sx={big}
        >
          {t('register.keypad.clear')}
        </Button>
        <Button
          variant="contained"
          size="large"
          startIcon={adding ? <CircularProgress size={18} color="inherit" /> : <AddIcon />}
          disabled={!canAdd}
          onClick={() => void add()}
          sx={{ minHeight: 56, flexGrow: 1, fontSize: '1.05rem', ...touchSx }}
        >
          {cents > 0
            ? t('register.adHoc.addAmount', { amount: fmt.money((cents / 100) * quantity) })
            : t('register.adHoc.add')}
        </Button>
      </Stack>
    </Stack>
  );
}
