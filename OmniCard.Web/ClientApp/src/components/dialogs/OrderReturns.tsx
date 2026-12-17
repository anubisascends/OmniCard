import { useEffect, useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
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
  DialogTitle,
  FormControlLabel,
  IconButton,
  InputAdornment,
  Link,
  MenuItem,
  Stack,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import DeleteIcon from '@mui/icons-material/Delete';
import ReceiptLongIcon from '@mui/icons-material/ReceiptLong';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { OrderDetailDto, OrderReturnDto, PaymentTender, ReturnLinePreviewDto, ReturnPreviewDto } from '../../api/types';
import { useManagerApproval } from '../staff/ManagerApproval';
import { useFormatters } from '../../i18n/format';
import { languageName } from '../../lib/languageName';
import { LocationPickerField } from '../LocationPickerField';
import { SelectField } from '../SelectField';

const TENDERS: PaymentTender[] = ['Cash', 'Card', 'Check', 'StoreCredit', 'GiftCard', 'RewardPoints', 'Other'];
const cents = (n: number) => Math.round(n * 100) / 100;

interface LinePick {
  quantity: number;
  restock: boolean;
  locationId: number | null;
}

interface RefundRow {
  tender: PaymentTender;
  /** '' = follow the suggested refund (first row only). */
  amount: string;
  reference: string;
}

const openReceipt = (orderId: number, returnId: number) =>
  window.open(api.orderReturnReceiptUrl(orderId, returnId), '_blank', 'noopener');

/** The returns already taken on an order: what came back, where it went and the money given back. */
export function OrderReturnsSection({ orderId, detail }: { orderId: number; detail: OrderDetailDto }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const returns = detail.returns ?? [];
  if (returns.length === 0) return null;
  return (
    <Stack spacing={1}>
      <Typography variant="subtitle1">{t('sales.orderDetail.returns.title')}</Typography>
      {returns.map((r) => (
        <Box key={r.id} sx={{ border: 1, borderColor: 'divider', borderRadius: 1, p: 1 }}>
          <Stack direction="row" alignItems="center" spacing={1}>
            <Typography variant="body2" sx={{ flexGrow: 1 }}>
              {r.isVoid && <Chip size="small" color="warning" label={t('sales.orderDetail.returns.voided')} sx={{ mr: 1 }} />}
              {fmt.dateTime(r.createdAt)} · {r.createdByName}
            </Typography>
            <Tooltip title={t('sales.orderDetail.returns.printReceipt')}>
              <IconButton size="small" aria-label={t('sales.orderDetail.returns.printReceipt')} onClick={() => openReceipt(orderId, r.id)}>
                <ReceiptLongIcon fontSize="small" />
              </IconButton>
            </Tooltip>
          </Stack>
          {r.reason && (
            <Typography variant="caption" color="text.secondary" component="div">
              {r.reason}
            </Typography>
          )}
          {r.lines.map((l) => (
            <Stack key={l.orderLineId} direction="row" justifyContent="space-between" spacing={1}>
              <Typography variant="body2" color="text.secondary">
                {t('sales.orderDetail.returns.lineSummary', { qty: fmt.number(l.quantity), name: l.name })}
                {' · '}
                {l.restocked
                  ? t('sales.orderDetail.returns.backTo', { location: l.locationName ?? '' })
                  : t('sales.orderDetail.returns.notRestocked')}
              </Typography>
              <Typography variant="body2">{fmt.money(l.refund)}</Typography>
            </Stack>
          ))}
          {r.refunds.map((p) => (
            <Stack key={p.id} direction="row" justifyContent="space-between">
              <Typography variant="body2" color="text.secondary">
                {t('sales.orderDetail.returns.refundedTo', { tender: t(`counter.tenders.${p.tender}`) })}
                {p.reference ? ` · ${p.reference}` : ''}
              </Typography>
              <Typography variant="body2">{fmt.money(-p.amount)}</Typography>
            </Stack>
          ))}
          {r.refunds.length === 0 && (
            <Typography variant="caption" color="text.secondary">
              {t('sales.orderDetail.returns.noRefund')}
            </Typography>
          )}
        </Box>
      ))}
    </Stack>
  );
}

/**
 * Return dialog (order panel ▸ Return): pick the copies coming back and how many, whether each goes back into stock
 * and where, and how the money goes back. A same-day counter sale can be voided from here in one step.
 */
export function ReturnDialog({
  open,
  orderId,
  onClose,
  onDone,
}: {
  open: boolean;
  orderId: number;
  onClose: () => void;
  onDone: (ret: OrderReturnDto) => void;
}) {
  const { t } = useTranslation();
  const preview = useQuery({
    queryKey: ['order-return-preview', orderId],
    queryFn: () => api.orderReturnPreview(orderId),
    enabled: open,
    gcTime: 0,
  });
  return (
    <Dialog open={open} onClose={onClose} maxWidth="md" fullWidth>
      <DialogTitle>{t('sales.orderDetail.returns.dialogTitle', { id: orderId })}</DialogTitle>
      {preview.isLoading ? (
        <DialogContent>
          <CircularProgress />
        </DialogContent>
      ) : preview.isError || !preview.data ? (
        <>
          <DialogContent>
            <Alert severity="error">{(preview.error as Error | null)?.message}</Alert>
          </DialogContent>
          <DialogActions>
            <Button onClick={onClose}>{t('common.actions.close')}</Button>
          </DialogActions>
        </>
      ) : (
        <ReturnForm key={preview.dataUpdatedAt} preview={preview.data} orderId={orderId} onClose={onClose} onDone={onDone} />
      )}
    </Dialog>
  );
}

function ReturnForm({
  preview,
  orderId,
  onClose,
  onDone,
}: {
  preview: ReturnPreviewDto;
  orderId: number;
  onClose: () => void;
  onDone: (ret: OrderReturnDto) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const [picks, setPicks] = useState<Record<number, LinePick>>(() =>
    Object.fromEntries(
      preview.lines.map((l) => [l.orderLineId, { quantity: 0, restock: !l.refundOnly, locationId: l.locationId ?? null }]),
    ),
  );
  const firstTender = useMemo<PaymentTender>(() => {
    // What points paid has its own row (below), so the first row is how the money was paid.
    const paid = preview.payments.filter((p) => p.amount > 0);
    const paidWith = (paid.find((p) => p.tender !== 'RewardPoints') ?? paid[0])?.tender ?? 'Cash';
    // The walk-in customer has no credit to refund to; a gift card's number has to be typed again.
    return paidWith === 'StoreCredit' && preview.customerCredit == null ? 'Cash' : paidWith;
  }, [preview]);
  // What points paid only goes back as points: the server refuses handing it out as money.
  const pointsCredit = preview.pointsCredit ?? 0;
  const [refunds, setRefunds] = useState<RefundRow[]>(() => {
    if (!preview.canRefund) return [];
    const rows: RefundRow[] = [{ tender: firstTender, amount: '', reference: '' }];
    if (pointsCredit > 0 && firstTender !== 'RewardPoints') rows.push({ tender: 'RewardPoints', amount: '', reference: '' });
    return rows;
  });
  const [reason, setReason] = useState('');

  const chosen = preview.lines.filter((l) => (picks[l.orderLineId]?.quantity ?? 0) > 0);
  const linesPaid = cents(chosen.reduce((sum, l) => sum + l.refundSteps[picks[l.orderLineId].quantity - 1], 0));
  const suggested = preview.maxRefund == null ? linesPaid : Math.min(linesPaid, preview.maxRefund);
  // Money that has to stay: the tax on what the customer keeps, which points can't pay.
  const taxKept = (preview.taxKept ?? 0) - chosen.reduce((sum, l) => sum + (l.taxSteps?.[picks[l.orderLineId].quantity - 1] ?? 0), 0);
  const moneyLeft = preview.maxRefund == null ? suggested : cents(Math.max(0, preview.maxRefund - pointsCredit - taxKept));
  const amountOf = (row: RefundRow, i: number): number => {
    if (row.amount.trim() !== '') return Number(row.amount);
    // Points take what the money that can go back doesn't cover.
    if (row.tender === 'RewardPoints')
      return i === 0 ? Math.min(suggested, pointsCredit) : cents(Math.min(pointsCredit, Math.max(0, suggested - moneyLeft)));
    if (i !== 0) return 0;
    // The first row follows the suggestion, less what the other rows already give back.
    const others = refunds.slice(1).reduce((sum, r, j) => sum + (amountOf(r, j + 1) || 0), 0);
    return cents(Math.max(0, suggested - others));
  };
  const refundTotal = cents(refunds.reduce((sum, r, i) => sum + (amountOf(r, i) || 0), 0));

  const setPick = (id: number, patch: Partial<LinePick>) =>
    setPicks((p) => ({ ...p, [id]: { ...p[id], ...patch } }));
  const setRow = (i: number, patch: Partial<RefundRow>) =>
    setRefunds((rows) => rows.map((r, j) => (j === i ? { ...r, ...patch } : r)));

  const problems: string[] = [];
  if (chosen.length === 0) problems.push(t('sales.orderDetail.returns.pickSomething'));
  if (chosen.some((l) => picks[l.orderLineId].restock && picks[l.orderLineId].locationId == null))
    problems.push(t('sales.orderDetail.returns.pickLocation'));
  if (refundTotal > suggested + 0.001) problems.push(t('sales.orderDetail.returns.tooMuch', { amount: fmt.money(suggested) }));
  const pointsTotal = cents(refunds.reduce((sum, r, i) => sum + (r.tender === 'RewardPoints' ? amountOf(r, i) || 0 : 0), 0));
  if (pointsTotal > pointsCredit) problems.push(t('rewards.refund.tooMuch', { amount: fmt.money(pointsCredit) }));
  else if (pointsCredit > 0 && cents(refundTotal - pointsTotal) > moneyLeft)
    problems.push(t('rewards.refund.tooMuchMoney', { amount: fmt.money(moneyLeft) }));
  if (refunds.some((r, i) => r.tender === 'GiftCard' && amountOf(r, i) > 0 && r.reference.trim().length < 6))
    problems.push(t('sales.orderDetail.returns.giftCardNumber'));

  const finish = (ret: OrderReturnDto) => {
    void qc.invalidateQueries({ queryKey: ['order', orderId] });
    void qc.invalidateQueries({ queryKey: ['orders'] });
    void qc.invalidateQueries({ queryKey: ['customers'] });
    void qc.invalidateQueries({ queryKey: ['customer-rewards'] });
    void qc.invalidateQueries({ queryKey: ['dashboard'] });
    onDone(ret);
  };
  const withApproval = useManagerApproval();
  const submit = useMutation({
    mutationFn: () =>
      withApproval(() => api.orderReturn(orderId, {
        lines: chosen.map((l) => ({
          orderLineId: l.orderLineId,
          quantity: picks[l.orderLineId].quantity,
          restock: picks[l.orderLineId].restock,
          locationId: picks[l.orderLineId].restock ? picks[l.orderLineId].locationId : null,
        })),
        refunds: refunds
          .map((r, i) => ({ tender: r.tender, amount: amountOf(r, i), reference: r.reference.trim() || null }))
          .filter((r) => r.amount > 0),
        reason: reason.trim() || null,
      })),
    onSuccess: finish,
  });
  const voidSale = useMutation({
    mutationFn: () => withApproval(() => api.orderVoid(orderId, reason.trim() || null)),
    onSuccess: finish,
  });

  const allBack = () =>
    setPicks((p) =>
      Object.fromEntries(
        preview.lines.map((l) => [l.orderLineId, { ...p[l.orderLineId], quantity: l.returnable }]),
      ),
    );

  return (
    <>
      <DialogContent>
        <Stack spacing={2}>
          {preview.refundNeedsApproval && (preview.canVoid || preview.canRefund) && (
            <Alert severity="warning">{t('staff.approval.returnHint')}</Alert>
          )}
          {preview.canVoid && (
            <Alert
              severity="info"
              action={
                <Button
                  color="warning"
                  size="small"
                  disabled={voidSale.isPending}
                  onClick={() => {
                    if (confirm(t('sales.orderDetail.returns.voidConfirm'))) voidSale.mutate();
                  }}
                >
                  {t('sales.orderDetail.returns.void')}
                </Button>
              }
            >
              {t('sales.orderDetail.returns.voidHint')}
            </Alert>
          )}

          <Stack direction="row" alignItems="center" justifyContent="space-between">
            <Typography variant="subtitle2">{t('sales.orderDetail.returns.whatComesBack')}</Typography>
            <Button size="small" onClick={allBack}>
              {t('sales.orderDetail.returns.everything')}
            </Button>
          </Stack>
          {preview.lines.map((l) => (
            <ReturnLineRow key={l.orderLineId} line={l} pick={picks[l.orderLineId]} onChange={(patch) => setPick(l.orderLineId, patch)} />
          ))}

          <TextField
            size="small"
            label={t('sales.orderDetail.returns.reason')}
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            slotProps={{ htmlInput: { maxLength: 300 } }}
          />

          <Typography variant="subtitle2">{t('sales.orderDetail.returns.refund')}</Typography>
          {!preview.canRefund ? (
            <Alert severity="info">{t('sales.orderDetail.returns.noRefundRight')}</Alert>
          ) : (
            <>
              <Typography variant="body2" color="text.secondary">
                {t('sales.orderDetail.returns.paidFor', { amount: fmt.money(linesPaid) })}
                {preview.maxRefund != null && preview.maxRefund < linesPaid
                  ? ` ${t('sales.orderDetail.returns.paidCap', { amount: fmt.money(preview.maxRefund) })}`
                  : ''}
              </Typography>
              {refunds.map((r, i) => (
                <Stack key={i} direction="row" spacing={1} alignItems="flex-start" flexWrap="wrap" useFlexGap>
                  <SelectField
                    size="small"
                    label={t('sales.orderDetail.returns.refundTo')}
                    value={r.tender}
                    onChange={(e) => setRow(i, { tender: e.target.value as PaymentTender, reference: '' })}
                    sx={{ minWidth: 175 }}
                  >
                    {TENDERS.filter(
                      (x) =>
                        (x !== 'StoreCredit' || preview.customerCredit != null) &&
                        (x !== 'RewardPoints' || (preview.pointsCredit ?? 0) > 0),
                    ).map((x) => (
                      <MenuItem key={x} value={x}>
                        {t(`counter.tenders.${x}`)}
                      </MenuItem>
                    ))}
                  </SelectField>
                  <TextField
                    size="small"
                    type="number"
                    label={t('counter.pay.amount')}
                    value={r.amount}
                    placeholder={String(amountOf(r, i))}
                    onChange={(e) => setRow(i, { amount: e.target.value })}
                    slotProps={{
                      inputLabel: { shrink: true },
                      htmlInput: { min: 0, step: 0.01 },
                      input: { startAdornment: <InputAdornment position="start">$</InputAdornment> },
                    }}
                    sx={{ width: 130 }}
                  />
                  {(r.tender === 'GiftCard' || r.tender === 'Card' || r.tender === 'Check' || r.tender === 'Other') && (
                    <TextField
                      size="small"
                      label={
                        r.tender === 'GiftCard'
                          ? t('counter.pay.giftCardNumber')
                          : r.tender === 'Card'
                            ? t('counter.pay.cardReference')
                            : r.tender === 'Check'
                              ? t('counter.pay.checkReference')
                              : t('counter.pay.otherReference')
                      }
                      value={r.reference}
                      required={r.tender === 'GiftCard'}
                      onChange={(e) => setRow(i, { reference: e.target.value })}
                      slotProps={{ htmlInput: { maxLength: r.tender === 'GiftCard' ? 40 : 100 } }}
                      sx={{ flexGrow: 1, minWidth: 160 }}
                    />
                  )}
                  {refunds.length > 1 && (
                    <IconButton
                      size="small"
                      aria-label={t('sales.orderDetail.returns.removeRefund')}
                      onClick={() => setRefunds((rows) => rows.filter((_, j) => j !== i))}
                    >
                      <DeleteIcon fontSize="small" />
                    </IconButton>
                  )}
                </Stack>
              ))}
              <Box>
                <Button
                  size="small"
                  startIcon={<AddIcon />}
                  onClick={() => setRefunds((rows) => [...rows, { tender: 'Cash', amount: '0', reference: '' }])}
                >
                  {t('sales.orderDetail.returns.splitRefund')}
                </Button>
              </Box>
              {refunds.some((r) => r.tender === 'RewardPoints') && pointsCredit > 0 && (
                <Typography variant="caption" color="text.secondary">
                  {t('rewards.refund.hint', { amount: fmt.money(pointsCredit) })}
                </Typography>
              )}
              {refunds.some((r) => r.tender === 'StoreCredit') && preview.customerCredit != null && (
                <Typography variant="caption" color="text.secondary">
                  {t('sales.orderDetail.returns.creditHint', { amount: fmt.money(preview.customerCredit) })}
                </Typography>
              )}
            </>
          )}

          {chosen.length > 0 && problems.length > 0 && <Alert severity="warning">{problems.join(' ')}</Alert>}
          {submit.isError && <Alert severity="error">{(submit.error as Error).message}</Alert>}
          {voidSale.isError && <Alert severity="error">{(voidSale.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Typography variant="body2" sx={{ flexGrow: 1, pl: 2 }} fontWeight={600}>
          {t('sales.orderDetail.returns.refundTotal', { amount: fmt.money(refundTotal) })}
        </Typography>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={problems.length > 0 || submit.isPending} onClick={() => submit.mutate()}>
          {submit.isPending ? t('common.states.saving') : t('sales.orderDetail.returns.takeReturn')}
        </Button>
      </DialogActions>
    </>
  );
}

function ReturnLineRow({
  line,
  pick,
  onChange,
}: {
  line: ReturnLinePreviewDto;
  pick: LinePick;
  onChange: (patch: Partial<LinePick>) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [text, setText] = useState(String(pick.quantity));
  useEffect(() => setText(String(pick.quantity)), [pick.quantity]);
  const commit = () => {
    const n = Math.max(0, Math.min(line.returnable, Math.floor(Number(text) || 0)));
    setText(String(n));
    if (n !== pick.quantity) onChange({ quantity: n });
  };
  const label = [
    line.name + (line.isFoil ? ' ✦' : ''),
    line.set,
    line.condition,
    line.language && line.language !== 'en' ? languageName(t, line.language) : null,
  ]
    .filter(Boolean)
    .join(' · ');

  return (
    <Box sx={{ borderBottom: 1, borderColor: 'divider', pb: 1 }}>
      <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
        <Box sx={{ flexGrow: 1, minWidth: 200 }}>
          <Typography variant="body2">{label}</Typography>
          <Typography variant="caption" color="text.secondary">
            {line.notReturnable
              ? line.notReturnable
              : t('sales.orderDetail.returns.soldReturned', { sold: fmt.number(line.sold), returned: fmt.number(line.returned) })}
          </Typography>
        </Box>
        {!line.notReturnable && (
          <>
            <TextField
              size="small"
              type="number"
              label={t('sales.orderDetail.returns.qty')}
              value={text}
              onChange={(e) => setText(e.target.value)}
              onBlur={commit}
              onKeyDown={(e) => {
                if (e.key === 'Enter') commit();
              }}
              slotProps={{ htmlInput: { min: 0, max: line.returnable, step: 1 } }}
              helperText={t('sales.orderDetail.returns.ofMax', { max: fmt.number(line.returnable) })}
              sx={{ width: 100 }}
            />
            <Typography variant="body2" sx={{ minWidth: 70, textAlign: 'right' }}>
              {pick.quantity > 0 ? fmt.money(line.refundSteps[pick.quantity - 1]) : ''}
            </Typography>
          </>
        )}
      </Stack>
      {pick.quantity > 0 && line.refundOnly && (
        <Typography variant="caption" color="text.secondary" component="div" sx={{ mt: 1 }}>
          {t('sales.orderDetail.returns.refundOnlyHint')}
        </Typography>
      )}
      {pick.quantity > 0 && !line.refundOnly && (
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap sx={{ mt: 1 }}>
          <FormControlLabel
            control={<Checkbox size="small" checked={pick.restock} onChange={(e) => onChange({ restock: e.target.checked })} />}
            label={t('sales.orderDetail.returns.restock')}
          />
          {pick.restock ? (
            <LocationPickerField
              size="small"
              label={t('sales.orderDetail.returns.backInto')}
              value={pick.locationId}
              onChange={(id) => onChange({ locationId: id })}
              sx={{ flexGrow: 1, minWidth: 220 }}
            />
          ) : (
            <Typography variant="caption" color="text.secondary">
              {t('sales.orderDetail.returns.notRestockedHint')}
            </Typography>
          )}
        </Stack>
      )}
    </Box>
  );
}

/** "Return" on the order panel, with the done banner (print the return receipt) after a return or void. */
export function ReturnButton({ orderId, isCounter }: { orderId: number; isCounter: boolean }) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const [done, setDone] = useState<OrderReturnDto | null>(null);
  return (
    <>
      <Stack direction="row" spacing={1} alignItems="center">
        <Button variant="outlined" onClick={() => { setDone(null); setOpen(true); }}>
          {isCounter ? t('sales.orderDetail.returns.returnOrVoid') : t('sales.orderDetail.returns.return')}
        </Button>
      </Stack>
      {done && (
        <Alert severity="success" onClose={() => setDone(null)}>
          {done.isVoid ? t('sales.orderDetail.returns.doneVoid') : t('sales.orderDetail.returns.done')}{' '}
          <Link component="button" onClick={() => openReceipt(orderId, done.id)}>
            {t('sales.orderDetail.returns.printReceipt')}
          </Link>
        </Alert>
      )}
      <ReturnDialog
        open={open}
        orderId={orderId}
        onClose={() => setOpen(false)}
        onDone={(ret) => {
          setOpen(false);
          setDone(ret);
          openReceipt(orderId, ret.id);
        }}
      />
    </>
  );
}
