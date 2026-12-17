import { useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  IconButton,
  InputAdornment,
  MenuItem,
  Paper,
  Stack,
  Switch,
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
import ArrowDownwardIcon from '@mui/icons-material/ArrowDownward';
import ArrowUpwardIcon from '@mui/icons-material/ArrowUpward';
import DeleteIcon from '@mui/icons-material/Delete';
import EditIcon from '@mui/icons-material/Edit';
import { api } from '../../api/client';
import type { RewardLevelDto, RewardLevelSaveRequest, RewardProgramDto, RewardQualification } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { pointsEarned } from '../../lib/rewardMath';
import { RewardLevelBadge } from '../rewards/RewardLevelBadge';
import { usePointsText } from '../rewards/useRewards';
import { SelectField } from '../SelectField';

/** A typed number, or null when it isn't one (or is out of range). */
function read(text: string, { min = 0, whole = false }: { min?: number; whole?: boolean } = {}): number | null {
  if (text.trim() === '') return null;
  const n = Number(text);
  return Number.isFinite(n) && n >= min && (!whole || Number.isInteger(n)) ? n : null;
}

/**
 * Settings ▸ Reward program (admins, OmniCard Server): the switch, what points are worth and when they can be used,
 * what each department earns, and the levels.
 */
export function RewardProgramCard() {
  // Never from the cache: the form starts from what it loads, and departments may have changed since.
  const program = useQuery({ queryKey: ['reward-program'], queryFn: api.rewardProgram, gcTime: 0 });
  if (program.isLoading) return <CircularProgress />;
  if (!program.data) return <Alert severity="error">{(program.error as Error | null)?.message}</Alert>;
  return (
    <Stack spacing={2}>
      <ProgramForm program={program.data} />
      <LevelsCard levels={program.data.levels} />
    </Stack>
  );
}

interface DepartmentRow {
  departmentId: number;
  name: string;
  isActive: boolean;
  /** '' = the default rate. */
  rate: string;
  eligible: boolean;
}

function ProgramForm({ program }: { program: RewardProgramDto }) {
  const { t } = useTranslation();
  const pointsText = usePointsText();
  const qc = useQueryClient();
  const [enabled, setEnabled] = useState(program.enabled);
  const [allowRedemption, setAllowRedemption] = useState(program.allowRedemption);
  const [defaultRate, setDefaultRate] = useState(String(program.defaultDollarsPerPoint));
  const [perDollar, setPerDollar] = useState(String(program.pointsPerDollar));
  const [minimum, setMinimum] = useState(String(program.minimumRedemptionPoints));
  const [allowNegative, setAllowNegative] = useState(program.allowNegativeBalance);
  const [rows, setRows] = useState<DepartmentRow[]>(() =>
    program.departments.map((d) => ({
      departmentId: d.departmentId,
      name: d.name,
      isActive: d.isActive,
      rate: d.dollarsPerPoint == null ? '' : String(d.dollarsPerPoint),
      eligible: d.isEligible,
    })),
  );

  const defaultValue = read(defaultRate);
  const perDollarValue = read(perDollar, { min: 1 });
  const minimumValue = read(minimum, { whole: true });
  const rateInvalid = (r: DepartmentRow) => r.rate.trim() !== '' && !((read(r.rate) ?? 0) > 0);
  const valid = defaultValue != null && perDollarValue != null && minimumValue != null && !rows.some(rateInvalid);

  const save = useMutation({
    mutationFn: () =>
      api.rewardProgramSave({
        enabled,
        allowRedemption,
        defaultDollarsPerPoint: defaultValue!,
        pointsPerDollar: perDollarValue!,
        minimumRedemptionPoints: minimumValue!,
        allowNegativeBalance: allowNegative,
        departments: rows.map((r) => ({ departmentId: r.departmentId, dollarsPerPoint: read(r.rate), isEligible: r.eligible })),
      }),
    onSuccess: (saved) => {
      qc.setQueryData(['reward-program'], saved);
      for (const key of ['reward-status', 'counter-cart', 'customer-rewards', 'customers'])
        void qc.invalidateQueries({ queryKey: [key] });
    },
  });
  /** An edit after saving takes the "Saved" note away. */
  const edit = (set: () => void) => {
    save.reset();
    set();
  };
  const setRow = (id: number, patch: Partial<DepartmentRow>) =>
    edit(() => setRows((all) => all.map((r) => (r.departmentId === id ? { ...r, ...patch } : r))));

  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 980 }}>
      <Stack spacing={2}>
        <Box>
          <Typography variant="h6">{t('rewards.settings.title')}</Typography>
          <Typography variant="body2" color="text.secondary">
            {t('rewards.settings.intro')}
          </Typography>
        </Box>
        <FormControlLabel
          control={<Switch checked={enabled} onChange={(e) => edit(() => setEnabled(e.target.checked))} />}
          label={t('rewards.settings.enabled')}
        />

        <Typography variant="subtitle1">{t('rewards.settings.redemptionTitle')}</Typography>
        <FormControlLabel
          control={<Switch checked={allowRedemption} onChange={(e) => edit(() => setAllowRedemption(e.target.checked))} />}
          label={t('rewards.settings.allowRedemption')}
        />
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
          <TextField
            size="small"
            type="number"
            label={t('rewards.settings.pointsPerDollar')}
            value={perDollar}
            error={perDollarValue == null}
            helperText={perDollarValue != null ? pointsText('settings.pointsPerDollarHint', perDollarValue) : ' '}
            onChange={(e) => edit(() => setPerDollar(e.target.value))}
            slotProps={{ htmlInput: { min: 1, step: 1 } }}
            sx={{ width: { sm: 220 } }}
          />
          <TextField
            size="small"
            type="number"
            label={t('rewards.settings.minimum')}
            value={minimum}
            error={minimumValue == null}
            helperText={minimumValue == null ? t('rewards.settings.wholeInvalid') : t('rewards.settings.minimumHint')}
            onChange={(e) => edit(() => setMinimum(e.target.value))}
            slotProps={{ htmlInput: { min: 0, step: 1 } }}
            sx={{ width: { sm: 220 } }}
          />
        </Stack>
        <Box>
          <FormControlLabel
            control={<Switch checked={allowNegative} onChange={(e) => edit(() => setAllowNegative(e.target.checked))} />}
            label={t('rewards.settings.allowNegative')}
            sx={{ ml: 0 }}
          />
          <Typography variant="body2" color="text.secondary">
            {t(allowNegative ? 'rewards.settings.allowNegativeOn' : 'rewards.settings.allowNegativeOff')}
          </Typography>
        </Box>

        <Box>
          <Typography variant="subtitle1">{t('rewards.settings.departmentsTitle')}</Typography>
          <Typography variant="body2" color="text.secondary">
            {t('rewards.settings.departmentsIntro')}
          </Typography>
        </Box>
        <TextField
          size="small"
          type="number"
          label={t('rewards.settings.defaultRate')}
          value={defaultRate}
          error={defaultValue == null}
          helperText={t('rewards.settings.defaultRateHint')}
          onChange={(e) => edit(() => setDefaultRate(e.target.value))}
          slotProps={{
            htmlInput: { min: 0, step: 0.01 },
            input: { startAdornment: <InputAdornment position="start">$</InputAdornment> },
          }}
          sx={{ maxWidth: 260 }}
        />
        <TableContainer>
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>{t('rewards.settings.colDepartment')}</TableCell>
                <TableCell>{t('rewards.settings.colRate')}</TableCell>
                <TableCell>{t('rewards.settings.colExample')}</TableCell>
                <TableCell align="right">{t('rewards.settings.colActive')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {rows.map((r) => {
                const rate = r.rate.trim() === '' ? (defaultValue ?? 0) : (read(r.rate) ?? 0);
                const earns = r.eligible ? pointsEarned(100, rate) : 0;
                return (
                  <TableRow key={r.departmentId}>
                    <TableCell>
                      {r.name}
                      {!r.isActive && <Chip size="small" label={t('rewards.settings.archived')} sx={{ ml: 1 }} />}
                    </TableCell>
                    <TableCell>
                      <TextField
                        size="small"
                        type="number"
                        value={r.rate}
                        placeholder={defaultRate}
                        disabled={!r.eligible}
                        error={rateInvalid(r)}
                        helperText={rateInvalid(r) ? t('rewards.settings.rateInvalid') : undefined}
                        onChange={(e) => setRow(r.departmentId, { rate: e.target.value })}
                        slotProps={{
                          htmlInput: { min: 0.01, step: 0.01, 'aria-label': `${t('rewards.settings.colRate')}: ${r.name}` },
                          input: { startAdornment: <InputAdornment position="start">$</InputAdornment> },
                        }}
                        sx={{ width: 130 }}
                      />
                    </TableCell>
                    <TableCell>
                      <Typography variant="body2" color={earns > 0 ? 'text.primary' : 'text.secondary'}>
                        {earns > 0 ? pointsText('points', earns) : t('rewards.settings.noPoints')}
                      </Typography>
                    </TableCell>
                    <TableCell align="right">
                      <Switch
                        checked={r.eligible}
                        onChange={(e) => setRow(r.departmentId, { eligible: e.target.checked })}
                        inputProps={{ 'aria-label': t('rewards.settings.activeLabel', { name: r.name }) }}
                      />
                    </TableCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
        </TableContainer>

        {save.isError && <Alert severity="error">{(save.error as Error).message}</Alert>}
        <Stack direction="row" spacing={2} alignItems="center">
          <Button variant="contained" disabled={!valid || save.isPending} onClick={() => save.mutate()}>
            {save.isPending ? t('common.states.saving') : t('rewards.settings.save')}
          </Button>
          {save.isSuccess && (
            <Typography variant="body2" color="success.main">
              {t('rewards.settings.saved')}
            </Typography>
          )}
        </Stack>
      </Stack>
    </Paper>
  );
}

function LevelsCard({ levels }: { levels: RewardLevelDto[] }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const pointsText = usePointsText();
  const qc = useQueryClient();
  const [editing, setEditing] = useState<RewardLevelDto | 'new' | null>(null);
  const [deleting, setDeleting] = useState<RewardLevelDto | null>(null);
  /** Loads the levels again; the form above keeps what's being typed. */
  const refresh = () => {
    for (const key of ['reward-program', 'customers', 'customer-rewards', 'counter-cart'])
      void qc.invalidateQueries({ queryKey: [key] });
  };
  const action = useMutation({ mutationFn: (run: () => Promise<unknown>) => run(), onSuccess: refresh });
  const move = (index: number, by: -1 | 1) => {
    const ids = levels.map((l) => l.id);
    [ids[index], ids[index + by]] = [ids[index + by], ids[index]];
    action.mutate(() => api.rewardLevelReorder(ids));
  };
  const qualifies = (l: RewardLevelDto) => {
    const spend = l.qualificationType === 'LifetimeSpend' || l.qualificationType === 'RollingSpend';
    const what = spend
      ? t('rewards.settings.qualifySpend', { amount: fmt.money(l.qualificationThreshold) })
      : pointsText('settings.qualifyPoints', l.qualificationThreshold);
    return l.qualificationDays ? `${what} ${t('rewards.settings.withinDays', { count: l.qualificationDays })}` : what;
  };

  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 980 }}>
      <Stack direction="row" alignItems="center" justifyContent="space-between" spacing={1}>
        <Typography variant="h6">{t('rewards.settings.levelsTitle')}</Typography>
        <Button variant="contained" size="small" onClick={() => setEditing('new')}>
          {t('rewards.settings.addLevel')}
        </Button>
      </Stack>
      <Typography variant="body2" color="text.secondary" gutterBottom>
        {t('rewards.settings.levelsIntro')}
      </Typography>
      {action.isError && !deleting && (
        <Alert severity="error" sx={{ my: 1 }} onClose={() => action.reset()}>
          {(action.error as Error).message}
        </Alert>
      )}
      {levels.length === 0 ? (
        <Typography variant="body2" sx={{ mt: 1 }}>
          {t('rewards.settings.noLevels')}
        </Typography>
      ) : (
        <TableContainer>
          <Table size="small" sx={{ mt: 1 }}>
            <TableHead>
              <TableRow>
                <TableCell>{t('rewards.settings.colLevel')}</TableCell>
                <TableCell>{t('rewards.settings.colQualifies')}</TableCell>
                <TableCell align="right">{t('rewards.settings.colMultiplier')}</TableCell>
                <TableCell align="right">{t('rewards.settings.colLevelBonus')}</TableCell>
                <TableCell align="right">{t('rewards.settings.colOrderBonus')}</TableCell>
                <TableCell align="right">{t('rewards.settings.colCustomers')}</TableCell>
                <TableCell align="right">{t('rewards.settings.colActions')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {levels.map((l, i) => (
                <TableRow key={l.id}>
                  <TableCell>
                    <RewardLevelBadge level={l} />
                  </TableCell>
                  <TableCell>{qualifies(l)}</TableCell>
                  <TableCell align="right">{fmt.number(l.pointMultiplier)}×</TableCell>
                  <TableCell align="right">{fmt.number(l.levelUpBonusPoints)}</TableCell>
                  <TableCell align="right">{fmt.number(l.perOrderBonusPoints)}</TableCell>
                  <TableCell align="right">{fmt.number(l.customers)}</TableCell>
                  <TableCell align="right" sx={{ whiteSpace: 'nowrap' }}>
                    <RowButton title={t('rewards.settings.moveUp')} disabled={i === 0 || action.isPending} onClick={() => move(i, -1)}>
                      <ArrowUpwardIcon fontSize="small" />
                    </RowButton>
                    <RowButton
                      title={t('rewards.settings.moveDown')}
                      disabled={i === levels.length - 1 || action.isPending}
                      onClick={() => move(i, 1)}
                    >
                      <ArrowDownwardIcon fontSize="small" />
                    </RowButton>
                    <RowButton title={t('common.actions.edit')} onClick={() => setEditing(l)}>
                      <EditIcon fontSize="small" />
                    </RowButton>
                    <RowButton
                      title={t('common.actions.delete')}
                      onClick={() => {
                        action.reset();
                        setDeleting(l);
                      }}
                    >
                      <DeleteIcon fontSize="small" />
                    </RowButton>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}

      {editing && (
        <LevelDialog
          level={editing === 'new' ? null : editing}
          onClose={() => setEditing(null)}
          onSaved={() => {
            setEditing(null);
            refresh();
          }}
        />
      )}
      {deleting && (
        <Dialog open onClose={() => setDeleting(null)} maxWidth="xs" fullWidth>
          <DialogTitle>{t('rewards.settings.deleteTitle', { name: deleting.name })}</DialogTitle>
          <DialogContent>
            <Typography variant="body2">{t('rewards.settings.deleteBody', { count: deleting.customers })}</Typography>
            {action.isError && (
              <Alert severity="error" sx={{ mt: 1 }}>
                {(action.error as Error).message}
              </Alert>
            )}
          </DialogContent>
          <DialogActions>
            <Button onClick={() => setDeleting(null)}>{t('common.actions.cancel')}</Button>
            <Button
              color="error"
              variant="contained"
              disabled={action.isPending}
              onClick={() => action.mutate(() => api.rewardLevelDelete(deleting.id), { onSuccess: () => setDeleting(null) })}
            >
              {t('common.actions.delete')}
            </Button>
          </DialogActions>
        </Dialog>
      )}
    </Paper>
  );
}

function RowButton({
  title,
  disabled,
  onClick,
  children,
}: {
  title: string;
  disabled?: boolean;
  onClick: () => void;
  children: ReactNode;
}) {
  return (
    <Tooltip title={title}>
      <span>
        <IconButton size="small" disabled={disabled} onClick={onClick} aria-label={title}>
          {children}
        </IconButton>
      </span>
    </Tooltip>
  );
}

const KINDS: RewardQualification[] = ['LifetimePoints', 'RollingPoints', 'LifetimeSpend', 'RollingSpend'];
const DEFAULT_COLOR = '#c0c0c0';

function LevelDialog({ level, onClose, onSaved }: { level: RewardLevelDto | null; onClose: () => void; onSaved: () => void }) {
  const { t } = useTranslation();
  const [name, setName] = useState(level?.name ?? '');
  const [color, setColor] = useState<string | null>(level ? (level.badgeColor ?? null) : DEFAULT_COLOR);
  const [kind, setKind] = useState<RewardQualification>(level?.qualificationType ?? 'LifetimePoints');
  const [threshold, setThreshold] = useState(String(level?.qualificationThreshold ?? ''));
  const [days, setDays] = useState(String(level?.qualificationDays ?? 365));
  const [multiplier, setMultiplier] = useState(String(level?.pointMultiplier ?? 1));
  const [levelBonus, setLevelBonus] = useState(String(level?.levelUpBonusPoints ?? 0));
  const [orderBonus, setOrderBonus] = useState(String(level?.perOrderBonusPoints ?? 0));

  const spend = kind === 'LifetimeSpend' || kind === 'RollingSpend';
  const rolling = kind === 'RollingPoints' || kind === 'RollingSpend';
  const values = {
    threshold: read(threshold, { whole: !spend }),
    days: rolling ? read(days, { min: 1, whole: true }) : null,
    multiplier: read(multiplier),
    levelBonus: read(levelBonus, { whole: true }),
    orderBonus: read(orderBonus, { whole: true }),
  };
  const valid =
    name.trim() !== '' &&
    values.threshold != null &&
    (!rolling || values.days != null) &&
    values.multiplier != null &&
    values.levelBonus != null &&
    values.orderBonus != null;

  const save = useMutation({
    mutationFn: () => {
      const body: RewardLevelSaveRequest = {
        name: name.trim(),
        badgeColor: color,
        qualificationType: kind,
        qualificationThreshold: values.threshold!,
        qualificationDays: values.days,
        pointMultiplier: values.multiplier!,
        levelUpBonusPoints: values.levelBonus!,
        perOrderBonusPoints: values.orderBonus!,
      };
      return level ? api.rewardLevelUpdate(level.id, body) : api.rewardLevelCreate(body);
    },
    onSuccess: onSaved,
  });

  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>{level ? t('rewards.settings.editTitle', { name: level.name }) : t('rewards.settings.addLevel')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <Stack direction="row" spacing={2} alignItems="center">
            <TextField
              label={t('rewards.settings.name')}
              size="small"
              autoFocus
              required
              value={name}
              onChange={(e) => setName(e.target.value)}
              slotProps={{ htmlInput: { maxLength: 50 } }}
              sx={{ flexGrow: 1 }}
            />
            <TextField
              label={t('rewards.settings.color')}
              size="small"
              type="color"
              value={color ?? '#ffffff'}
              onChange={(e) => setColor(e.target.value)}
              slotProps={{ inputLabel: { shrink: true } }}
              sx={{ width: 110 }}
            />
            <Button size="small" disabled={color == null} onClick={() => setColor(null)}>
              {t('rewards.settings.noColor')}
            </Button>
          </Stack>
          {name.trim() && (
            <Box>
              <RewardLevelBadge level={{ id: 0, name: name.trim(), badgeColor: color }} />
            </Box>
          )}
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
            <SelectField
              size="small"
              label={t('rewards.settings.qualifiesBy')}
              value={kind}
              onChange={(e) => setKind(e.target.value as RewardQualification)}
              sx={{ flexGrow: 1 }}
            >
              {KINDS.map((k) => (
                <MenuItem key={k} value={k}>
                  {t(`rewards.settings.kinds.${k}`)}
                </MenuItem>
              ))}
            </SelectField>
            <TextField
              size="small"
              type="number"
              required
              label={t('rewards.settings.threshold')}
              value={threshold}
              error={threshold !== '' && values.threshold == null}
              onChange={(e) => setThreshold(e.target.value)}
              slotProps={{
                htmlInput: { min: 0, step: spend ? 0.01 : 1 },
                input: spend ? { startAdornment: <InputAdornment position="start">$</InputAdornment> } : undefined,
              }}
              sx={{ width: { sm: 140 } }}
            />
            {rolling && (
              <TextField
                size="small"
                type="number"
                required
                label={t('rewards.settings.days')}
                value={days}
                error={values.days == null}
                onChange={(e) => setDays(e.target.value)}
                slotProps={{ htmlInput: { min: 1, max: 3650, step: 1 } }}
                sx={{ width: { sm: 100 } }}
              />
            )}
          </Stack>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
            <TextField
              size="small"
              type="number"
              label={t('rewards.settings.multiplier')}
              value={multiplier}
              error={values.multiplier == null}
              helperText={t('rewards.settings.multiplierHint')}
              onChange={(e) => setMultiplier(e.target.value)}
              slotProps={{ htmlInput: { min: 0, max: 100, step: 0.05 } }}
              sx={{ flex: 1 }}
            />
            <TextField
              size="small"
              type="number"
              label={t('rewards.settings.levelBonus')}
              value={levelBonus}
              error={values.levelBonus == null}
              helperText={values.levelBonus == null ? t('rewards.settings.wholeInvalid') : undefined}
              onChange={(e) => setLevelBonus(e.target.value)}
              slotProps={{ htmlInput: { min: 0, step: 1 } }}
              sx={{ flex: 1 }}
            />
            <TextField
              size="small"
              type="number"
              label={t('rewards.settings.orderBonus')}
              value={orderBonus}
              error={values.orderBonus == null}
              helperText={values.orderBonus == null ? t('rewards.settings.wholeInvalid') : t('rewards.settings.orderBonusHint')}
              onChange={(e) => setOrderBonus(e.target.value)}
              slotProps={{ htmlInput: { min: 0, step: 1 } }}
              sx={{ flex: 1 }}
            />
          </Stack>
          {save.isError && <Alert severity="error">{(save.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={!valid || save.isPending} onClick={() => save.mutate()}>
          {save.isPending ? t('common.states.saving') : t('common.actions.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
