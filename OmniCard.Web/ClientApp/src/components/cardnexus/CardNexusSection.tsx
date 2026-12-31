import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link as RouterLink } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Button,
  Checkbox,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  LinearProgress,
  Link,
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
import { api } from '../../api/client';
import type { CardNexusJobDto, CardNexusListingAccountDto, CardNexusListingDto } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useSite } from '../../context/SiteContext';
import { useDebounced } from '../../lib/useDebounced';
import { useFormatters } from '../../i18n/format';
import { CardNexusChip } from './CardNexusChip';
import { CardNexusListDialog } from './CardNexusListDialog';
import { refreshCardNexus } from './useCardNexus';

const STATUSES = ['listed', 'pending', 'error', 'soldOut', 'removing', 'notConnected'];
const PAGE = 50;

/** Sales ▸ CardNexus: what is for sale there, what CardNexus refused, and the full reconciliation. */
export function CardNexusSection() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { siteId, multiSite } = useSite();
  const { can } = usePermissions();
  const canEdit = can('sales.listings.edit');
  const [text, setText] = useState('');
  const q = useDebounced(text, 300);
  const [status, setStatus] = useState('');
  const [page, setPage] = useState(0);
  const [selected, setSelected] = useState<number[]>([]);
  const [pricing, setPricing] = useState<number[] | null>(null);

  const listings = useQuery({
    queryKey: ['cardnexus-listings', siteId ?? null, q, status, page],
    queryFn: () => api.cardNexusListings({ siteId, q, status, skip: page * PAGE, take: PAGE }),
    placeholderData: (old) => old,
    // The sync works in the background: watch it while something is on its way.
    refetchInterval: (query) => ((query.state.data?.statusCounts.pending ?? 0) + (query.state.data?.statusCounts.removing ?? 0) > 0 ? 5000 : 30_000),
  });
  const done = () => {
    setSelected([]);
    refreshCardNexus(qc);
  };
  const delist = useMutation({ mutationFn: api.cardNexusDelist, onSuccess: done });
  const retry = useMutation({ mutationFn: api.cardNexusRetry, onSuccess: done });

  if (listings.isError) return <Alert severity="error">{(listings.error as Error).message}</Alert>;
  if (!listings.data) return <LinearProgress />;
  const { items, total, statusCounts, accounts } = listings.data;
  const actionError = delist.error ?? retry.error;
  const pick = (id: number) => setSelected((s) => (s.includes(id) ? s.filter((x) => x !== id) : [...s, id]));
  const allPicked = items.length > 0 && items.every((i) => selected.includes(i.lotId));

  return (
    <Stack spacing={2} data-testid="cardnexus-section">
      {accounts.length === 0 && (
        <Alert severity="info">
          {t('sales.cardNexus.notConnected')}{' '}
          {can('settings.view') && (
            <Link component={RouterLink} to="/settings/cardnexus">
              {t('sales.cardNexus.connect')}
            </Link>
          )}
        </Alert>
      )}
      {accounts.map((a) => (
        <AccountPanel key={a.settingsId} account={a} canEdit={canEdit} />
      ))}

      <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
        <TextField
          size="small"
          label={t('sales.cardNexus.search')}
          value={text}
          onChange={(e) => {
            setText(e.target.value);
            setPage(0);
          }}
        />
        {STATUSES.filter((s) => statusCounts[s] || s === status).map((s) => (
          <Chip
            key={s}
            label={t('sales.cardNexus.statusCount', { state: t(`sales.cardNexus.status.${s}`), count: statusCounts[s] ?? 0 })}
            color={status === s ? 'primary' : 'default'}
            aria-pressed={status === s}
            onClick={() => {
              setStatus(status === s ? '' : s);
              setPage(0);
              setSelected([]);
            }}
          />
        ))}
      </Stack>

      {selected.length > 0 && canEdit && (
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
          <Typography variant="body2">{t('sales.cardNexus.selected', { count: selected.length })}</Typography>
          {can('sales.listings.create') && <Button onClick={() => setPricing(selected)}>{t('sales.cardNexus.changePrice')}</Button>}
          <Button disabled={retry.isPending} onClick={() => retry.mutate(selected)}>
            {t('sales.cardNexus.sendAgain')}
          </Button>
          <Button color="error" disabled={delist.isPending} onClick={() => delist.mutate(selected)}>
            {t('sales.cardNexus.delist')}
          </Button>
        </Stack>
      )}
      {actionError && <Alert severity="error">{(actionError as Error).message}</Alert>}

      {total === 0 ? (
        <Typography color="text.secondary">{t(q || status ? 'sales.cardNexus.noMatch' : 'sales.cardNexus.empty')}</Typography>
      ) : (
        <Paper variant="outlined">
          <TableContainer>
            <Table size="small" aria-label={t('sales.cardNexus.tableLabel')}>
              <TableHead>
                <TableRow>
                  {canEdit && (
                    <TableCell padding="checkbox">
                      <Checkbox
                        checked={allPicked}
                        onChange={() => setSelected(allPicked ? [] : items.map((i) => i.lotId))}
                        slotProps={{ input: { 'aria-label': t('sales.cardNexus.selectPage') } }}
                      />
                    </TableCell>
                  )}
                  <TableCell>{t('common.labels.name')}</TableCell>
                  <TableCell>{t('common.labels.location')}</TableCell>
                  <TableCell>{t('common.labels.status')}</TableCell>
                  <TableCell align="right">{t('sales.cardNexus.onCardNexus')}</TableCell>
                  <TableCell align="right">{t('sales.cardNexus.free')}</TableCell>
                  <TableCell align="right">{t('common.labels.price')}</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {items.map((i) => (
                  <TableRow key={i.lotId} hover selected={selected.includes(i.lotId)}>
                    {canEdit && (
                      <TableCell padding="checkbox">
                        <Checkbox
                          checked={selected.includes(i.lotId)}
                          onChange={() => pick(i.lotId)}
                          slotProps={{ input: { 'aria-label': t('sales.cardNexus.selectRow', { name: i.name ?? i.customId }) } }}
                        />
                      </TableCell>
                    )}
                    <TableCell>
                      <Typography variant="body2">{i.name ?? t('sales.cardNexus.gone')}</Typography>
                      <Typography variant="caption" color="text.secondary">
                        {[i.setCode?.toUpperCase(), i.collectorNumber && `#${i.collectorNumber}`, i.slab ?? i.condition, i.isFoil && t('common.labels.foil')]
                          .filter(Boolean)
                          .join(' · ')}
                      </Typography>
                    </TableCell>
                    <TableCell>{[multiSite && i.siteName, i.locationName].filter(Boolean).join(' · ')}</TableCell>
                    <TableCell>
                      <CardNexusChip status={i.status} plain />
                      <Problem item={i} />
                    </TableCell>
                    <TableCell align="right">{fmt.number(i.onCardNexus)}</TableCell>
                    <TableCell align="right">{fmt.number(i.free)}</TableCell>
                    <TableCell align="right">
                      {i.listedPrice != null || i.targetPrice != null ? fmt.money(i.listedPrice ?? i.targetPrice, i.currency ?? undefined) : '—'}
                      {i.price != null && (
                        <Typography variant="caption" color="text.secondary" component="div">
                          {t('sales.cardNexus.ownPrice')}
                        </Typography>
                      )}
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </TableContainer>
          <TablePagination
            component="div"
            count={total}
            page={Math.min(page, Math.max(0, Math.ceil(total / PAGE) - 1))}
            rowsPerPage={PAGE}
            rowsPerPageOptions={[PAGE]}
            onPageChange={(_, p) => setPage(p)}
          />
        </Paper>
      )}

      {accounts.length > 0 && <Jobs siteId={siteId} />}
      {pricing && <CardNexusListDialog lotIds={pricing} onClose={() => setPricing(null)} onDone={() => setSelected([])} />}
    </Stack>
  );
}

function Problem({ item }: { item: CardNexusListingDto }) {
  const { t, i18n } = useTranslation();
  const fmt = useFormatters();
  const key = `sales.cardNexus.errors.${item.errorCode}`;
  const text = item.errorCode
    ? // A currency error names the currencies, which only the server's text has.
      i18n.exists(key)
      ? t(key)
      : item.error
    : item.settleUntil && t('sales.cardNexus.settling', { until: fmt.dateTime(item.settleUntil) });
  return text ? (
    <Typography variant="caption" color={item.errorCode ? 'error' : 'text.secondary'} component="div">
      {text}
    </Typography>
  ) : null;
}

/** One CardNexus account: when its stock was last in step, and what can be done with all of it. */
function AccountPanel({ account, canEdit }: { account: CardNexusListingAccountDto; canEdit: boolean }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { can } = usePermissions();
  const [asking, setAsking] = useState(false);
  const link = useMutation({ mutationFn: () => api.cardNexusLink(account.settingsId), onSuccess: () => refreshCardNexus(qc) });
  const reconcile = useMutation({
    mutationFn: () => api.cardNexusReconcile(account.settingsId),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['cardnexus-jobs'] }),
    onSettled: () => setAsking(false),
  });
  const error = link.error ?? reconcile.error;
  return (
    <Paper variant="outlined" sx={{ p: 2 }}>
      <Stack spacing={1.5}>
        <Stack direction="row" spacing={1} alignItems="center" justifyContent="space-between" flexWrap="wrap" useFlexGap>
          <div>
            <Typography variant="subtitle1">
              {[account.siteName ?? t('sales.cardNexus.storeAccount'), account.username, account.currency].filter(Boolean).join(' · ')}
            </Typography>
            <Typography variant="body2" color="text.secondary">
              {account.lastSyncAt ? t('sales.cardNexus.lastSync', { at: fmt.dateTime(account.lastSyncAt) }) : t('sales.cardNexus.neverSynced')}
              {account.nightlyReconcile && ` ${t('sales.cardNexus.nightlyOn')}`}
            </Typography>
          </div>
          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
            {can('sales.listings.create') && (
              <Button disabled={link.isPending} onClick={() => link.mutate()}>
                {t('sales.cardNexus.link')}
              </Button>
            )}
            {canEdit && (
              <Button variant="outlined" onClick={() => setAsking(true)}>
                {t('sales.cardNexus.reconcile')}
              </Button>
            )}
          </Stack>
        </Stack>
        {account.lastError && <Alert severity="error">{t('sales.cardNexus.syncFailed', { error: account.lastError })}</Alert>}
        {link.data && (
          <Alert severity="success" onClose={() => link.reset()}>
            {t('sales.cardNexus.linked', { count: link.data.linked })}{' '}
            {link.data.unknown > 0 && t('sales.cardNexus.linkUnknown', { count: link.data.unknown })}
          </Alert>
        )}
        {error && <Alert severity="error">{(error as Error).message}</Alert>}
      </Stack>
      <Dialog open={asking} onClose={() => setAsking(false)} maxWidth="sm">
        <DialogTitle>{t('sales.cardNexus.reconcileDialog.title')}</DialogTitle>
        <DialogContent>
          <Stack spacing={2}>
            <Typography variant="body2">{t('sales.cardNexus.reconcileDialog.text')}</Typography>
            <Alert severity="warning">{t('sales.cardNexus.reconcileDialog.warning')}</Alert>
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setAsking(false)}>{t('common.actions.cancel')}</Button>
          <Button variant="contained" color="warning" disabled={reconcile.isPending} onClick={() => reconcile.mutate()}>
            {t('sales.cardNexus.reconcileDialog.confirm')}
          </Button>
        </DialogActions>
      </Dialog>
    </Paper>
  );
}

const JOB_COLORS = { pending: 'info', processing: 'info', completed: 'success', failed: 'error' } as const;

function Jobs({ siteId }: { siteId?: number }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [errorsOf, setErrorsOf] = useState<CardNexusJobDto | null>(null);
  const jobs = useQuery({
    queryKey: ['cardnexus-jobs', siteId ?? null],
    queryFn: () => api.cardNexusJobs(siteId),
    refetchInterval: (query) => (query.state.data?.some((j) => !j.completedAt) ? 4000 : false),
  });
  if (!jobs.data?.length) return null;
  return (
    <Paper variant="outlined" data-testid="cardnexus-jobs">
      <Typography variant="subtitle1" sx={{ p: 2, pb: 1 }}>
        {t('sales.cardNexus.jobs.title')}
      </Typography>
      <TableContainer>
        <Table size="small" aria-label={t('sales.cardNexus.jobs.title')}>
          <TableHead>
            <TableRow>
              <TableCell>{t('sales.cardNexus.jobs.started')}</TableCell>
              <TableCell>{t('sales.cardNexus.jobs.by')}</TableCell>
              <TableCell>{t('common.labels.status')}</TableCell>
              <TableCell align="right">{t('sales.cardNexus.jobs.lines')}</TableCell>
              <TableCell align="right">{t('sales.cardNexus.jobs.refused')}</TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            {jobs.data.map((j) => (
              <TableRow key={j.id}>
                <TableCell>{fmt.dateTime(j.startedAt)}</TableCell>
                <TableCell>{[j.isNightly ? t('sales.cardNexus.jobs.nightly') : j.startedBy, j.siteName].filter(Boolean).join(' · ')}</TableCell>
                <TableCell>
                  <Chip size="small" color={JOB_COLORS[j.status]} label={t(`sales.cardNexus.jobs.status.${j.status}`)} />
                  {j.error && (
                    <Typography variant="caption" color="error" component="div">
                      {j.error}
                    </Typography>
                  )}
                </TableCell>
                <TableCell align="right">{t('sales.cardNexus.jobs.progress', { done: fmt.number(j.succeeded), total: fmt.number(j.total) })}</TableCell>
                <TableCell align="right">
                  {j.hasRowErrors ? (
                    <Link component="button" variant="body2" onClick={() => setErrorsOf(j)}>
                      {t('sales.cardNexus.jobs.showErrors', { count: j.failed })}
                    </Link>
                  ) : (
                    fmt.number(j.failed)
                  )}
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </TableContainer>
      {errorsOf && <JobErrors job={errorsOf} onClose={() => setErrorsOf(null)} />}
    </Paper>
  );
}

function JobErrors({ job, onClose }: { job: CardNexusJobDto; onClose: () => void }) {
  const { t } = useTranslation();
  const errors = useQuery({ queryKey: ['cardnexus-job-errors', job.id], queryFn: () => api.cardNexusJobErrors(job.id) });
  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>{t('sales.cardNexus.jobs.errorsTitle')}</DialogTitle>
      <DialogContent>
        {errors.isError && <Alert severity="error">{(errors.error as Error).message}</Alert>}
        {errors.isLoading && <LinearProgress />}
        <Stack spacing={1}>
          {errors.data?.map((e, n) => (
            <div key={n}>
              <Typography variant="body2">{e.name ?? t('sales.cardNexus.gone')}</Typography>
              <Typography variant="caption" color="error">
                {[e.code, e.message].filter(Boolean).join(': ')}
              </Typography>
            </div>
          ))}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.close')}</Button>
      </DialogActions>
    </Dialog>
  );
}
