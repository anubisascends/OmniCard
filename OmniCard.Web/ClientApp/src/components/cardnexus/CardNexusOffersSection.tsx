import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link as RouterLink } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  LinearProgress,
  Link,
  MenuItem,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TablePagination,
  TableRow,
  TextField,
  Typography,
} from '@mui/material';
import SyncIcon from '@mui/icons-material/Sync';
import { ApiError, api } from '../../api/client';
import type { CardNexusOfferDto, CardNexusOfferPageDto } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useSite } from '../../context/SiteContext';
import { useFormatters } from '../../i18n/format';
import { SelectField } from '../SelectField';
import { counterAmount, discountOf } from './offerModel';

const PAGE = 25;
const FILTERS = ['toAnswer', 'open', 'closed', 'all'];
type Answer = 'accept' | 'decline' | 'counter' | 'cancel';
const ANSWERS: Answer[] = ['accept', 'counter', 'decline', 'cancel'];

/** Sales ▸ CardNexus offers: what buyers offer for the store's copies, and answering them. */
export function CardNexusOffersSection() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { siteId } = useSite();
  const [status, setStatus] = useState('open');
  const [page, setPage] = useState(0);
  const offers = useQuery({
    queryKey: ['cardnexus-offers', siteId ?? null, status, page],
    queryFn: () => api.cardNexusOffers({ siteId, status: status === 'all' ? '' : status, skip: page * PAGE, take: PAGE }),
    placeholderData: (old) => old,
    refetchInterval: 30_000,
  });
  const sync = useMutation({
    mutationFn: () => api.cardNexusOffersSync(siteId),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['cardnexus-offers'] }),
  });

  if (offers.isError) return <Alert severity="error">{(offers.error as Error).message}</Alert>;
  if (!offers.data) return <LinearProgress />;
  const { items, total, toAnswer, accounts } = offers.data;
  return (
    <Stack spacing={2} data-testid="cardnexus-offers">
      {accounts.length === 0 && (
        <Alert severity="info">
          {t('sales.cardNexus.notConnected')}{' '}
          <Link component={RouterLink} to="/settings/cardnexus">
            {t('sales.cardNexus.connect')}
          </Link>
        </Alert>
      )}
      {accounts.map((a) => {
        const name = a.siteName ?? t('sales.cardNexus.storeAccount');
        return (
          <div key={a.settingsId}>
            {a.missingScopes.length > 0 && (
              <Alert severity="warning">{t('sales.cardNexusOffers.missingScopes', { account: name, scopes: a.missingScopes.join(', ') })}</Alert>
            )}
            {a.lastError && <Alert severity="error">{t('sales.cardNexusOffers.readFailed', { account: name, error: a.lastError })}</Alert>}
          </div>
        );
      })}
      <Stack direction="row" spacing={2} alignItems="center" flexWrap="wrap" useFlexGap>
        <SelectField
          size="small"
          label={t('sales.cardNexusOffers.show')}
          value={status}
          onChange={(e) => {
            setStatus(e.target.value);
            setPage(0);
          }}
          sx={{ minWidth: 200 }}
        >
          {FILTERS.map((f) => (
            <MenuItem key={f} value={f}>
              {t(`sales.cardNexusOffers.filters.${f}`)}
            </MenuItem>
          ))}
        </SelectField>
        {accounts.length > 0 && (
          <Button variant="outlined" startIcon={<SyncIcon />} disabled={sync.isPending} onClick={() => sync.mutate()}>
            {t('sales.cardNexusOffers.refresh')}
          </Button>
        )}
        <Typography variant="body2" color="text.secondary">
          {t('sales.cardNexusOffers.toAnswer', { count: toAnswer })}
        </Typography>
      </Stack>
      {sync.error && <Alert severity="error">{(sync.error as Error).message}</Alert>}
      {items.length === 0 && <Typography color="text.secondary">{t('sales.cardNexusOffers.empty')}</Typography>}
      {items.map((o) => (
        <Offer key={o.id} offer={o} fmt={fmt} />
      ))}
      {total > PAGE && (
        <TablePagination component="div" count={total} page={page} rowsPerPage={PAGE} rowsPerPageOptions={[PAGE]} onPageChange={(_, p) => setPage(p)} />
      )}
    </Stack>
  );
}

function Offer({ offer: o, fmt }: { offer: CardNexusOfferDto; fmt: ReturnType<typeof useFormatters> }) {
  const { t } = useTranslation();
  const { can } = usePermissions();
  const showCost = can('reports.financials');
  // The offer as it was when the dialog opened: what is answered is what was shown, also after a refresh behind it.
  const [asking, setAsking] = useState<{ answer: Answer; seen: CardNexusOfferDto } | null>(null);
  const money = (v: number) => fmt.money(v, o.currency);
  const open = o.status === 'pending' || o.status === 'countered';
  const waits = open && o.awaitingResponseFrom === 'seller';
  const state = waits ? 'toAnswer' : open ? 'waiting' : o.status;
  return (
    <Paper variant="outlined" sx={{ p: 2 }} data-testid="cardnexus-offer">
      <Stack spacing={1.5}>
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
          <Typography variant="subtitle1">{t('sales.cardNexusOffers.from', { buyer: o.buyerUsername })}</Typography>
          <Chip
            size="small"
            color={waits ? 'warning' : o.status === 'accepted' ? 'success' : 'default'}
            label={t(`sales.cardNexusOffers.state.${state}`, { defaultValue: o.status })}
          />
          {o.siteName && <Chip size="small" variant="outlined" label={o.siteName} />}
          <Typography variant="body2" color="text.secondary">
            {fmt.dateTime(o.updatedAt)}
          </Typography>
        </Stack>
        <Stack direction="row" spacing={3} flexWrap="wrap" useFlexGap>
          <Amount
            label={t(o.proposalBy === 'seller' ? 'sales.cardNexusOffers.yourOffer' : 'sales.cardNexusOffers.offered')}
            value={money(o.offeredAmount)}
            hint={t('sales.cardNexusOffers.below', { percent: fmt.percent(discountOf(o.offeredAmount, o.originalAmount)) })}
          />
          <Amount label={t('sales.cardNexusOffers.listed')} value={money(o.originalAmount)} />
          <Amount label={t('sales.cardNexusOffers.market')} value={o.marketTotal == null ? '—' : fmt.money(o.marketTotal)} />
          {showCost && <Amount label={t('sales.cardNexusOffers.cost')} value={o.costTotal == null ? '—' : fmt.money(o.costTotal)} />}
        </Stack>
        {o.status === 'accepted' && o.expiresAt && (
          <Typography variant="body2">{t('sales.cardNexusOffers.buyBefore', { at: fmt.dateTime(o.expiresAt) })}</Typography>
        )}
        {o.status === 'voided' && o.voidReason && (
          <Typography variant="body2">{t(`sales.cardNexusOffers.voidReasons.${o.voidReason}`, { defaultValue: o.voidReason })}</Typography>
        )}
        {o.lines.length > 0 && (
          <TableContainer>
            <Table size="small" aria-label={t('sales.cardNexusOffers.itemsOf', { buyer: o.buyerUsername })}>
              <TableHead>
                <TableRow>
                  <TableCell>{t('sales.cardNexusOffers.item')}</TableCell>
                  <TableCell>{t('sales.cardNexusOffers.condition')}</TableCell>
                  <TableCell align="right">{t('sales.cardNexusOffers.quantity')}</TableCell>
                  <TableCell align="right">{t('sales.cardNexusOffers.listedEach')}</TableCell>
                  <TableCell align="right">{t('sales.cardNexusOffers.offeredEach')}</TableCell>
                  <TableCell align="right">{t('sales.cardNexusOffers.marketEach')}</TableCell>
                  {showCost && <TableCell align="right">{t('sales.cardNexusOffers.costEach')}</TableCell>}
                </TableRow>
              </TableHead>
              <TableBody>
                {o.lines.map((l, i) => (
                  <TableRow key={i}>
                    <TableCell>
                      {l.productName}
                      <Typography variant="caption" color="text.secondary" component="div">
                        {l.lotId
                          ? [l.setCode, l.collectorNumber && `#${l.collectorNumber}`, l.free != null && t('sales.cardNexusOffers.free', { count: l.free })]
                              .filter(Boolean)
                              .join(' · ')
                          : t('sales.cardNexusOffers.notLinked')}
                      </Typography>
                    </TableCell>
                    <TableCell>{[l.condition, l.isFoil && t('sales.cardNexusOffers.foil'), l.language].filter(Boolean).join(' · ') || '—'}</TableCell>
                    <TableCell align="right">{fmt.number(l.quantity)}</TableCell>
                    <TableCell align="right">{money(l.originalUnitPrice)}</TableCell>
                    <TableCell align="right">{l.offeredUnitPrice == null ? '—' : money(l.offeredUnitPrice)}</TableCell>
                    <TableCell align="right">{l.marketPrice == null ? '—' : fmt.money(l.marketPrice)}</TableCell>
                    {showCost && <TableCell align="right">{l.unitCost == null ? '—' : fmt.money(l.unitCost)}</TableCell>}
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </TableContainer>
        )}
        {o.actions.length > 0 && (
          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
            {ANSWERS.filter((a) => o.actions.includes(a)).map((a) => (
              <Button
                key={a}
                size="small"
                variant={a === 'accept' ? 'contained' : 'outlined'}
                color={a === 'decline' || a === 'cancel' ? 'inherit' : 'primary'}
                onClick={() => setAsking({ answer: a, seen: o })}
              >
                {t(`sales.cardNexusOffers.answers.${a}`)}
              </Button>
            ))}
          </Stack>
        )}
      </Stack>
      {asking && <AnswerDialog answer={asking.answer} offer={asking.seen} onClose={() => setAsking(null)} />}
    </Paper>
  );
}

function Amount({ label, value, hint }: { label: string; value: string; hint?: string }) {
  return (
    <div>
      <Typography variant="caption" color="text.secondary" component="div">
        {label}
      </Typography>
      <Typography variant="h6" component="span">
        {value}
      </Typography>{' '}
      {hint && (
        <Typography variant="caption" color="text.secondary">
          {hint}
        </Typography>
      )}
    </div>
  );
}

/** Asks before anything is answered. When the offer changed meanwhile nothing was; the dialog then only says so. */
function AnswerDialog({ answer, offer: o, onClose }: { answer: Answer; offer: CardNexusOfferDto; onClose: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const [text, setText] = useState('');
  const amount = counterAmount(text, o.minCounter, o.originalAmount);
  const money = (v: number) => fmt.money(v, o.currency);
  const show = (next: CardNexusOfferDto) =>
    qc.setQueriesData<CardNexusOfferPageDto>({ queryKey: ['cardnexus-offers'] }, (old) =>
      old && { ...old, items: old.items.map((i) => (i.id === next.id ? next : i)) },
    );
  const send = useMutation({
    mutationFn: () =>
      api.cardNexusOfferAnswer(o.id, { action: answer, proposalId: o.proposalId ?? null, total: answer === 'counter' ? amount : null }),
    onSuccess: (next) => {
      show(next);
      onClose();
    },
    onError: (e) => {
      const now = e instanceof ApiError ? (e.body as { offer?: CardNexusOfferDto } | undefined)?.offer : undefined;
      if (now) show(now);
    },
    onSettled: () => qc.invalidateQueries({ queryKey: ['cardnexus-offers'] }),
  });
  const changed = send.error instanceof ApiError && (send.error.body as { reason?: string } | undefined)?.reason === 'offerChanged';
  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="xs" data-testid="cardnexus-answer-dialog">
      <DialogTitle>{t(`sales.cardNexusOffers.ask.${answer}.title`)}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <Typography variant="body2">
            {t(`sales.cardNexusOffers.ask.${answer}.text`, { buyer: o.buyerUsername, amount: money(o.offeredAmount), listed: money(o.originalAmount) })}
          </Typography>
          {answer === 'counter' && !changed && (
            <TextField
              autoFocus
              label={t('sales.cardNexusOffers.ask.amount', { currency: o.currency })}
              value={text}
              onChange={(e) => setText(e.target.value)}
              error={!!text && amount == null}
              helperText={t('sales.cardNexusOffers.ask.range', { min: money(o.minCounter), max: money(o.originalAmount) })}
              slotProps={{ htmlInput: { inputMode: 'decimal' } }}
            />
          )}
          {send.error && <Alert severity={changed ? 'warning' : 'error'}>{(send.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.close')}</Button>
        {!changed && (
          <Button variant="contained" disabled={send.isPending || (answer === 'counter' && amount == null)} onClick={() => send.mutate()}>
            {t(`sales.cardNexusOffers.answers.${answer}`)}
          </Button>
        )}
      </DialogActions>
    </Dialog>
  );
}
