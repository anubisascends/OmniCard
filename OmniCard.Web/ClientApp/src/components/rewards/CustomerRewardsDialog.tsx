import { useEffect, useState } from 'react';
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
  TableRow,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import LockIcon from '@mui/icons-material/Lock';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { CustomerDto, CustomerRewardsDto, RewardProgressDto } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useFormatters } from '../../i18n/format';
import { useIsPhone } from '../../lib/responsive';
import { OrderDetailDrawer } from '../dialogs/OrderDetailDrawer';
import { SelectField } from '../SelectField';
import { RewardLevelBadge } from './RewardLevelBadge';
import { usePointsText } from './useRewards';

/** A customer's rewards: level, points and what they're worth, how far the next level is, the history (sales open
 * their order), and — with the Adjust store credit and reward points permission — points and level changes by hand. */
export function CustomerRewardsDialog({ customer, onClose }: { customer: CustomerDto | null; onClose: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const pointsText = usePointsText();
  const { can } = usePermissions();
  const isPhone = useIsPhone();
  const id = customer?.id ?? null;
  const rewards = useQuery({ queryKey: ['customer-rewards', id], queryFn: () => api.customerRewards(id!), enabled: id != null });
  // An order opened from the history: the dialog steps aside while its panel is open.
  const [openOrderId, setOpenOrderId] = useState<number | null>(null);
  const data = rewards.data;

  return (
    <>
      <Dialog open={customer !== null && openOrderId == null} onClose={onClose} maxWidth="md" fullWidth fullScreen={isPhone}>
        <DialogTitle>{t('rewards.customer.title', { name: customer?.name ?? '' })}</DialogTitle>
        <DialogContent dividers>
          {rewards.isLoading && <CircularProgress />}
          {rewards.isError && <Alert severity="error">{(rewards.error as Error).message}</Alert>}
          {data?.walkIn && <Alert severity="info">{t('rewards.customer.walkIn')}</Alert>}
          {data && !data.walkIn && (
            <Stack spacing={2}>
              {!data.enabled && <Alert severity="info">{t('rewards.customer.off')}</Alert>}
              <Stack direction="row" spacing={4} flexWrap="wrap" useFlexGap>
                <Box>
                  <Typography variant="overline" color="text.secondary">
                    {t('rewards.customer.balance')}
                  </Typography>
                  <Typography variant="h4">{fmt.number(data.balance)}</Typography>
                  <Typography variant="body2" color="text.secondary">
                    {t('rewards.customer.worth', { amount: fmt.money(data.creditValue) })}
                  </Typography>
                </Box>
                <Box>
                  <Typography variant="overline" color="text.secondary" component="div">
                    {t('rewards.customer.level')}
                  </Typography>
                  <Stack direction="row" spacing={1} alignItems="center" sx={{ my: 0.5 }}>
                    {data.level ? (
                      <RewardLevelBadge level={data.level} size="medium" />
                    ) : (
                      <Typography>{t('rewards.noLevel')}</Typography>
                    )}
                    {data.levelLocked && (
                      <Tooltip title={t('rewards.customer.lockedHint')}>
                        <Chip size="small" variant="outlined" icon={<LockIcon />} label={t('rewards.customer.locked')} />
                      </Tooltip>
                    )}
                  </Stack>
                  <Typography variant="body2" color="text.secondary">
                    {pointsText('customer.lifetime', data.lifetimePoints)}
                  </Typography>
                </Box>
              </Stack>
              {data.next ? (
                <LevelProgress next={data.next} />
              ) : (
                data.level &&
                !data.levelLocked && (
                  <Typography variant="body2" color="text.secondary">
                    {t('rewards.customer.topLevel')}
                  </Typography>
                )
              )}

              {can('sales.customers.credit') && <AdjustPoints customerId={data.customerId} />}
              {can('sales.customers.credit') && data.levels.length > 0 && <SetLevel rewards={data} />}

              <Typography variant="subtitle2">{t('rewards.customer.history')}</Typography>
              {data.entries.length === 0 ? (
                <Typography variant="body2" color="text.secondary">
                  {t('rewards.customer.empty')}
                </Typography>
              ) : (
                <TableContainer component={Paper} variant="outlined">
                  <Table size="small">
                    <TableHead>
                      <TableRow>
                        <TableCell>{t('rewards.customer.colDate')}</TableCell>
                        <TableCell>{t('rewards.customer.colType')}</TableCell>
                        <TableCell align="right">{t('rewards.customer.colPoints')}</TableCell>
                        <TableCell align="right">{t('rewards.customer.colBalance')}</TableCell>
                        <TableCell>{t('rewards.customer.colDescription')}</TableCell>
                        <TableCell>{t('rewards.customer.colBy')}</TableCell>
                      </TableRow>
                    </TableHead>
                    <TableBody>
                      {data.entries.map((e) => (
                        <TableRow key={e.id}>
                          <TableCell sx={{ whiteSpace: 'nowrap' }}>{fmt.dateTime(e.createdAt)}</TableCell>
                          <TableCell sx={{ whiteSpace: 'nowrap' }}>
                            {t(`rewards.customer.types.${e.type}`, { defaultValue: e.type })}
                          </TableCell>
                          <TableCell align="right" sx={{ color: e.points < 0 ? 'error.main' : 'success.main' }}>
                            {fmt.number(e.points, { signDisplay: 'exceptZero' })}
                          </TableCell>
                          <TableCell align="right">{fmt.number(e.balanceAfter)}</TableCell>
                          <TableCell>
                            {e.orderId != null && can('sales.orders.view') ? (
                              <Link component="button" variant="body2" textAlign="left" onClick={() => setOpenOrderId(e.orderId!)}>
                                {e.description}
                              </Link>
                            ) : (
                              e.description
                            )}
                          </TableCell>
                          <TableCell>{e.createdByName}</TableCell>
                        </TableRow>
                      ))}
                    </TableBody>
                  </Table>
                </TableContainer>
              )}
            </Stack>
          )}
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose}>{t('common.actions.close')}</Button>
        </DialogActions>
      </Dialog>
      <OrderDetailDrawer orderId={openOrderId} onClose={() => setOpenOrderId(null)} />
    </>
  );
}

function LevelProgress({ next }: { next: RewardProgressDto }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const spend = next.qualificationType === 'LifetimeSpend' || next.qualificationType === 'RollingSpend';
  const show = (n: number) => (spend ? fmt.money(n) : fmt.number(n));
  const share = next.threshold > 0 ? Math.min(100, Math.max(0, (next.current / next.threshold) * 100)) : 100;
  const label = t('rewards.customer.next', { level: next.level.name });
  return (
    <Box>
      <Stack direction="row" justifyContent="space-between" spacing={1} sx={{ mb: 0.5 }}>
        <Typography variant="body2" fontWeight={600}>
          {label}
        </Typography>
        <Typography variant="body2" color="text.secondary">
          {t(spend ? 'rewards.customer.progressSpend' : 'rewards.customer.progressPoints', {
            current: show(next.current),
            threshold: show(next.threshold),
          })}
          {next.qualificationDays ? ` ${t('rewards.customer.inDays', { count: next.qualificationDays })}` : ''}
        </Typography>
      </Stack>
      <LinearProgress variant="determinate" value={share} aria-label={label} sx={{ height: 8, borderRadius: 4 }} />
    </Box>
  );
}

/** Every change here answers with the customer's rewards as they are now. */
function useRewardChange(customerId: number) {
  const qc = useQueryClient();
  return (updated: CustomerRewardsDto) => {
    qc.setQueryData(['customer-rewards', customerId], updated);
    void qc.invalidateQueries({ queryKey: ['customers'] });
    void qc.invalidateQueries({ queryKey: ['counter-cart'] });
  };
}

function AdjustPoints({ customerId }: { customerId: number }) {
  const { t } = useTranslation();
  const changed = useRewardChange(customerId);
  const [points, setPoints] = useState('');
  const [reason, setReason] = useState('');
  const value = Number(points);
  const adjust = useMutation({
    mutationFn: () => api.customerPointsAdjust(customerId, value, reason.trim()),
    onSuccess: (updated) => {
      changed(updated);
      setPoints('');
      setReason('');
    },
  });
  const canApply = points.trim() !== '' && Number.isInteger(value) && value !== 0 && reason.trim() !== '';
  return (
    <Paper variant="outlined" sx={{ p: 2 }}>
      <Typography variant="subtitle2">{t('rewards.customer.adjustTitle')}</Typography>
      <Typography variant="caption" color="text.secondary" component="div" sx={{ mb: 1 }}>
        {t('rewards.customer.adjustHelp')}
      </Typography>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} alignItems={{ sm: 'flex-start' }}>
        <TextField
          size="small"
          type="number"
          label={t('rewards.customer.adjustPoints')}
          value={points}
          onChange={(e) => setPoints(e.target.value)}
          slotProps={{ htmlInput: { step: 1 } }}
          sx={{ width: { sm: 140 } }}
        />
        <TextField
          size="small"
          required
          label={t('rewards.customer.reason')}
          value={reason}
          onChange={(e) => setReason(e.target.value)}
          slotProps={{ htmlInput: { maxLength: 300 } }}
          sx={{ flexGrow: 1 }}
        />
        <Button variant="contained" disabled={!canApply || adjust.isPending} onClick={() => adjust.mutate()}>
          {t('rewards.customer.apply')}
        </Button>
      </Stack>
      {adjust.isError && (
        <Alert severity="error" sx={{ mt: 1 }}>
          {(adjust.error as Error).message}
        </Alert>
      )}
    </Paper>
  );
}

function SetLevel({ rewards }: { rewards: CustomerRewardsDto }) {
  const { t } = useTranslation();
  const changed = useRewardChange(rewards.customerId);
  const current = rewards.level?.id ?? 0;
  const [levelId, setLevelId] = useState(current);
  const [locked, setLocked] = useState(rewards.levelLocked);
  // A sale or an adjustment may move the level while this is open.
  useEffect(() => {
    setLevelId(current);
    setLocked(rewards.levelLocked);
  }, [current, rewards.levelLocked]);
  const save = useMutation({
    mutationFn: () => api.customerRewardLevel(rewards.customerId, levelId || null, locked),
    onSuccess: changed,
  });
  return (
    <Paper variant="outlined" sx={{ p: 2 }}>
      <Typography variant="subtitle2">{t('rewards.customer.levelTitle')}</Typography>
      <Typography variant="caption" color="text.secondary" component="div" sx={{ mb: 1 }}>
        {t('rewards.customer.levelHelp')}
      </Typography>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} alignItems={{ sm: 'center' }}>
        <SelectField
          size="small"
          label={t('rewards.customer.level')}
          value={levelId}
          onChange={(e) => setLevelId(Number(e.target.value))}
          sx={{ minWidth: 200 }}
        >
          <MenuItem value={0}>{t('rewards.noLevel')}</MenuItem>
          {rewards.levels.map((l) => (
            <MenuItem key={l.id} value={l.id}>
              {l.name}
            </MenuItem>
          ))}
        </SelectField>
        <FormControlLabel
          control={<Checkbox size="small" checked={locked} onChange={(e) => setLocked(e.target.checked)} />}
          label={t('rewards.customer.lock')}
          sx={{ flexGrow: 1 }}
        />
        <Button
          variant="contained"
          disabled={save.isPending || (levelId === current && locked === rewards.levelLocked)}
          onClick={() => save.mutate()}
        >
          {t('rewards.customer.saveLevel')}
        </Button>
      </Stack>
      {save.isError && (
        <Alert severity="error" sx={{ mt: 1 }}>
          {(save.error as Error).message}
        </Alert>
      )}
    </Paper>
  );
}
