import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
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
  Paper,
  Radio,
  RadioGroup,
  Stack,
  Switch,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import ArchiveIcon from '@mui/icons-material/Archive';
import ArrowDownwardIcon from '@mui/icons-material/ArrowDownward';
import ArrowUpwardIcon from '@mui/icons-material/ArrowUpward';
import DeleteIcon from '@mui/icons-material/Delete';
import EditIcon from '@mui/icons-material/Edit';
import UnarchiveIcon from '@mui/icons-material/Unarchive';
import { api, ApiError } from '../../api/client';
import type { CounterSiteTaxDto, DepartmentDto } from '../../api/types';
import { useEdition } from '../../context/useEdition';
import { useFormatters } from '../../i18n/format';

/**
 * Settings ▸ Departments (admins): the store's departments — TCG Singles, TCG Sealed, Accessories… — in the order
 * pickers and reports list them. Any department can be renamed (the standard ones keep their internal key) and can
 * follow the site's tax rate or charge its own (0 % = tax-exempt). One in use is archived rather than deleted.
 * OmniCard Personal has no counter, so it shows no tax.
 */
export function DepartmentsCard() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { isPersonal } = useEdition();
  const [showArchived, setShowArchived] = useState(false);
  const [editing, setEditing] = useState<DepartmentDto | 'new' | null>(null);
  const [deleting, setDeleting] = useState<DepartmentDto | null>(null);
  const departments = useQuery({ queryKey: ['departments'], queryFn: () => api.departments() });
  const counter = useQuery({ queryKey: ['counter-settings'], queryFn: api.counterSettings, enabled: !isPersonal });
  const siteRates = counter.data?.sites ?? [];

  const invalidate = () => qc.invalidateQueries({ queryKey: ['departments'] });
  const action = useMutation({
    mutationFn: (run: () => Promise<unknown>) => run(),
    onSuccess: invalidate,
  });

  const all = departments.data ?? [];
  const active = all.filter((d) => d.isActive);
  const shown = showArchived ? all : active;
  const move = (id: number, by: -1 | 1) => {
    const ids = active.map((d) => d.id);
    const at = ids.indexOf(id);
    const to = at + by;
    if (at < 0 || to < 0 || to >= ids.length) return;
    [ids[at], ids[to]] = [ids[to], ids[at]];
    action.mutate(() => api.departmentReorder(ids));
  };

  const pct = (rate: number) => fmt.percent(rate / 100, 4);
  const taxText = (d: DepartmentDto) => {
    if (d.taxRatePercent == null)
      return siteRates.length === 1
        ? t('settings.departments.taxSiteOne', { rate: pct(siteRates[0].ratePercent) })
        : t('settings.departments.taxSite');
    return d.taxRatePercent === 0
      ? t('settings.departments.taxExempt')
      : t('settings.departments.taxCustom', { rate: pct(d.taxRatePercent) });
  };

  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 980 }}>
      <Stack direction="row" alignItems="center" justifyContent="space-between" spacing={1} flexWrap="wrap">
        <Typography variant="h6">{t('settings.departments.title')}</Typography>
        <Stack direction="row" alignItems="center" spacing={1}>
          <FormControlLabel
            control={<Switch size="small" checked={showArchived} onChange={(e) => setShowArchived(e.target.checked)} />}
            label={t('settings.departments.showArchived')}
          />
          <Button variant="contained" size="small" onClick={() => setEditing('new')}>
            {t('settings.departments.add')}
          </Button>
        </Stack>
      </Stack>
      <Typography variant="body2" color="text.secondary" gutterBottom>
        {isPersonal ? t('settings.departments.descriptionPersonal') : t('settings.departments.description')}
      </Typography>
      {!isPersonal && siteRates.length > 1 && (
        <Typography variant="body2" color="text.secondary" gutterBottom>
          {t('settings.departments.siteRates', {
            rates: siteRates.map((s: CounterSiteTaxDto) => `${s.siteName} ${pct(s.ratePercent)}`).join(', '),
          })}
        </Typography>
      )}
      {action.error instanceof ApiError && (
        <Alert severity="error" sx={{ my: 1 }} onClose={() => action.reset()}>
          {action.error.message}
        </Alert>
      )}

      {departments.isLoading ? (
        <CircularProgress size={24} sx={{ mt: 1 }} />
      ) : (
        <Table size="small" sx={{ mt: 1 }}>
          <TableHead>
            <TableRow>
              <TableCell>{t('settings.departments.colName')}</TableCell>
              <TableCell>{t('settings.departments.colDescription')}</TableCell>
              {!isPersonal && <TableCell>{t('settings.departments.colTax')}</TableCell>}
              <TableCell align="right">{t('settings.departments.colProducts')}</TableCell>
              <TableCell align="right">{t('settings.users.colActions')}</TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            {shown.map((d) => {
              const index = active.findIndex((a) => a.id === d.id);
              return (
                <TableRow key={d.id} sx={d.isActive ? undefined : { opacity: 0.6 }}>
                  <TableCell>
                    {d.name}
                    {d.systemKey && (
                      <Tooltip title={t('settings.departments.standardTooltip')}>
                        <Chip label={t('settings.departments.standard')} size="small" variant="outlined" sx={{ ml: 1 }} />
                      </Tooltip>
                    )}
                    {!d.isActive && <Chip label={t('settings.departments.archived')} size="small" sx={{ ml: 1 }} />}
                  </TableCell>
                  <TableCell>
                    <Typography variant="body2" color="text.secondary">
                      {d.description}
                    </Typography>
                  </TableCell>
                  {!isPersonal && (
                    <TableCell>
                      <Typography variant="body2" color={d.taxRatePercent == null ? 'text.secondary' : 'text.primary'}>
                        {taxText(d)}
                      </Typography>
                    </TableCell>
                  )}
                  <TableCell align="right">{fmt.number(d.products)}</TableCell>
                  <TableCell align="right" sx={{ whiteSpace: 'nowrap' }}>
                    {d.isActive && (
                      <>
                        <Tooltip title={t('settings.departments.moveUp')}>
                          <span>
                            <IconButton size="small" disabled={index <= 0 || action.isPending} onClick={() => move(d.id, -1)}>
                              <ArrowUpwardIcon fontSize="small" />
                            </IconButton>
                          </span>
                        </Tooltip>
                        <Tooltip title={t('settings.departments.moveDown')}>
                          <span>
                            <IconButton
                              size="small"
                              disabled={index >= active.length - 1 || action.isPending}
                              onClick={() => move(d.id, 1)}
                            >
                              <ArrowDownwardIcon fontSize="small" />
                            </IconButton>
                          </span>
                        </Tooltip>
                      </>
                    )}
                    <Tooltip title={t('common.actions.edit')}>
                      <IconButton size="small" onClick={() => setEditing(d)}>
                        <EditIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                    {d.isActive ? (
                      <Tooltip title={d.canArchive ? t('settings.departments.archive') : t('settings.departments.cantArchive')}>
                        <span>
                          <IconButton
                            size="small"
                            disabled={!d.canArchive || action.isPending}
                            onClick={() => action.mutate(() => api.departmentArchive(d.id))}
                          >
                            <ArchiveIcon fontSize="small" />
                          </IconButton>
                        </span>
                      </Tooltip>
                    ) : (
                      <Tooltip title={t('settings.departments.restore')}>
                        <IconButton size="small" disabled={action.isPending} onClick={() => action.mutate(() => api.departmentRestore(d.id))}>
                          <UnarchiveIcon fontSize="small" />
                        </IconButton>
                      </Tooltip>
                    )}
                    <Tooltip title={d.canDelete ? t('common.actions.delete') : t('settings.departments.cantDelete')}>
                      <span>
                        <IconButton size="small" color="error" disabled={!d.canDelete} onClick={() => setDeleting(d)}>
                          <DeleteIcon fontSize="small" />
                        </IconButton>
                      </span>
                    </Tooltip>
                  </TableCell>
                </TableRow>
              );
            })}
          </TableBody>
        </Table>
      )}

      {editing && (
        <DepartmentDialog
          department={editing === 'new' ? null : editing}
          showTax={!isPersonal}
          siteRates={siteRates}
          onClose={() => setEditing(null)}
          onSaved={() => {
            setEditing(null);
            invalidate();
          }}
        />
      )}
      {deleting && (
        <Dialog open onClose={() => setDeleting(null)} maxWidth="xs" fullWidth>
          <DialogTitle>{t('settings.departments.deleteTitle', { name: deleting.name })}</DialogTitle>
          <DialogContent>
            <Typography variant="body2">{t('settings.departments.deleteBody')}</Typography>
            {action.error instanceof ApiError && <Alert severity="error" sx={{ mt: 1 }}>{action.error.message}</Alert>}
          </DialogContent>
          <DialogActions>
            <Button onClick={() => setDeleting(null)}>{t('common.actions.cancel')}</Button>
            <Button
              color="error"
              variant="contained"
              disabled={action.isPending}
              onClick={() =>
                action.mutate(() => api.departmentDelete(deleting.id), { onSuccess: () => setDeleting(null) })
              }
            >
              {t('common.actions.delete')}
            </Button>
          </DialogActions>
        </Dialog>
      )}
    </Paper>
  );
}

function DepartmentDialog({
  department,
  showTax,
  siteRates,
  onClose,
  onSaved,
}: {
  department: DepartmentDto | null;
  showTax: boolean;
  siteRates: CounterSiteTaxDto[];
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [name, setName] = useState(department?.name ?? '');
  const [description, setDescription] = useState(department?.description ?? '');
  const [mode, setMode] = useState<'site' | 'custom'>(department?.taxRatePercent == null ? 'site' : 'custom');
  const [rate, setRate] = useState(department?.taxRatePercent != null ? String(department.taxRatePercent) : '');
  const parsedRate = rate.trim() === '' ? NaN : Number(rate);
  const rateValid = mode === 'site' || (Number.isFinite(parsedRate) && parsedRate >= 0 && parsedRate <= 50);

  const save = useMutation({
    mutationFn: () => {
      const body = {
        name: name.trim(),
        description: description.trim() || null,
        // Personal has no counter: a rate set on Server is kept as it is.
        taxRatePercent: !showTax ? (department?.taxRatePercent ?? null) : mode === 'site' ? null : parsedRate,
      };
      return department ? api.departmentUpdate(department.id, body) : api.departmentCreate(body);
    },
    onSuccess: onSaved,
  });

  const siteRateText =
    siteRates.length === 1
      ? t('settings.departments.useSiteRateOne', { rate: fmt.percent(siteRates[0].ratePercent / 100, 4) })
      : t('settings.departments.useSiteRate');

  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>
        {department ? t('settings.departments.editTitle', { name: department.name }) : t('settings.departments.add')}
      </DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          {department?.systemKey && (
            <Alert severity="info">{t('settings.departments.renameStandard')}</Alert>
          )}
          <TextField
            label={t('settings.departments.colName')}
            size="small"
            autoFocus
            required
            value={name}
            onChange={(e) => setName(e.target.value)}
            inputProps={{ maxLength: 100 }}
          />
          <TextField
            label={t('settings.departments.colDescription')}
            size="small"
            multiline
            minRows={2}
            value={description}
            onChange={(e) => setDescription(e.target.value)}
            inputProps={{ maxLength: 500 }}
          />
          {showTax && (
            <Stack spacing={1}>
              <Typography variant="subtitle2">{t('settings.departments.taxHeading')}</Typography>
              <RadioGroup value={mode} onChange={(e) => setMode(e.target.value as 'site' | 'custom')}>
                <FormControlLabel value="site" control={<Radio size="small" />} label={siteRateText} />
                <FormControlLabel value="custom" control={<Radio size="small" />} label={t('settings.departments.ownRate')} />
              </RadioGroup>
              {mode === 'custom' && (
                <TextField
                  label={t('settings.departments.rate')}
                  size="small"
                  type="number"
                  value={rate}
                  onChange={(e) => setRate(e.target.value)}
                  error={rate.trim() !== '' && !rateValid}
                  helperText={t('settings.departments.rateHelp')}
                  inputProps={{ min: 0, max: 50, step: 0.0001 }}
                  InputProps={{ endAdornment: <InputAdornment position="end">%</InputAdornment> }}
                  sx={{ maxWidth: 220 }}
                />
              )}
              <Typography variant="caption" color="text.secondary">
                {t('settings.departments.taxPrecedence')}
              </Typography>
            </Stack>
          )}
          {save.error instanceof ApiError && <Alert severity="error">{save.error.message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={!name.trim() || !rateValid || save.isPending} onClick={() => save.mutate()}>
          {save.isPending ? t('common.states.saving') : t('common.actions.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
