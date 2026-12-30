import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Chip,
  IconButton,
  InputAdornment,
  LinearProgress,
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
import RestartAltIcon from '@mui/icons-material/RestartAlt';
import { api } from '../../api/client';
import type { AccountingAccountDto, AccountingAccountType, AccountingChartDto } from '../../api/types';
import { SelectField } from '../SelectField';

const TYPES: AccountingAccountType[] = ['Asset', 'Liability', 'Revenue', 'ContraRevenue', 'Expense'];
const MAX = { name: 150, code: 30, note: 500 };

/** Settings ▸ Accounting: the store's own account for each bucket the accounting export posts to, and which revenue
 * account each department's sales go to. */
export function AccountingCard() {
  const chart = useQuery({ queryKey: ['accounting-chart'], queryFn: api.accountingChart });
  if (chart.error) return <Alert severity="error">{(chart.error as Error).message}</Alert>;
  if (!chart.data) return <LinearProgress />;
  // A new chart (another one saved, or this one) starts the form over.
  return <ChartForm key={chart.dataUpdatedAt} chart={chart.data} />;
}

type AccountEdit = { name: string; code: string; note: string };
const editOf = (a: AccountingAccountDto): AccountEdit => ({ name: a.name, code: a.code ?? '', note: a.note ?? '' });

function ChartForm({ chart }: { chart: AccountingChartDto }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const [edits, setEdits] = useState<Record<string, AccountEdit>>({});
  const [posts, setPosts] = useState<Record<number, string>>({});
  const save = useMutation({
    mutationFn: () =>
      api.accountingChartSave({
        accounts: Object.entries(edits).map(([account, e]) => ({ account, ...e })),
        departments: Object.entries(posts).map(([id, account]) => ({ departmentId: Number(id), account })),
      }),
    onSuccess: (saved) => {
      qc.invalidateQueries({ queryKey: ['accounting-journal'] });
      qc.setQueryData(['accounting-chart'], saved);
    },
  });

  const value = (a: AccountingAccountDto) => edits[a.account] ?? editOf(a);
  const edit = (a: AccountingAccountDto, change: Partial<AccountEdit>) =>
    setEdits((all) => {
      const next = { ...value(a), ...all[a.account], ...change };
      const saved = editOf(a);
      const { [a.account]: _, ...rest } = all;
      return next.name === saved.name && next.code === saved.code && next.note === saved.note ? rest : { ...rest, [a.account]: next };
    });
  const nameOf = (account: string) => {
    const a = chart.accounts.find((x) => x.account === account);
    return a ? value(a).name.trim() || a.defaultName : account;
  };
  const dirty = Object.keys(edits).length > 0 || Object.keys(posts).length > 0;
  const saveBar = (
    <Stack direction="row" spacing={1} alignItems="center">
      <Button variant="contained" disabled={!dirty || save.isPending} onClick={() => save.mutate()}>
        {save.isPending ? t('common.states.saving') : t('common.actions.save')}
      </Button>
      <Button disabled={!dirty || save.isPending} onClick={() => { setEdits({}); setPosts({}); }}>{t('common.actions.cancel')}</Button>
    </Stack>
  );

  return (
    <Stack spacing={2}>
      <Paper variant="outlined" sx={{ p: 2 }}>
        <Typography variant="h6">{t('settings.accounting.title')}</Typography>
        <Typography variant="body2" color="text.secondary" sx={{ mb: 2, maxWidth: 800 }}>{t('settings.accounting.help')}</Typography>
        <TableContainer>
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell sx={{ minWidth: 220 }}>{t('settings.accounting.bucket')}</TableCell>
                <TableCell sx={{ minWidth: 260 }}>{t('settings.accounting.accountName')}</TableCell>
                <TableCell sx={{ minWidth: 110, width: 130 }}>{t('settings.accounting.code')}</TableCell>
                <TableCell sx={{ minWidth: 180 }}>{t('settings.accounting.note')}</TableCell>
              </TableRow>
            </TableHead>
            {TYPES.map((type) => (
              <TableBody key={type}>
                <TableRow>
                  <TableCell colSpan={4} sx={{ bgcolor: 'action.hover', fontWeight: 600 }}>{t(`settings.accounting.types.${type}`)}</TableCell>
                </TableRow>
                {chart.accounts.filter((a) => a.type === type).map((a) => {
                  const v = value(a);
                  const label = (field: string) => `${a.defaultName}: ${field}`;
                  return (
                    <TableRow key={a.account} data-testid={`account-${a.account}`}>
                      <TableCell>
                        <Typography variant="body2">{a.defaultName}</Typography>
                        <Typography variant="caption" color="text.secondary">{a.basis}</Typography>
                      </TableCell>
                      <TableCell>
                        <TextField
                          size="small"
                          fullWidth
                          value={v.name}
                          error={!v.name.trim()}
                          helperText={v.name.trim() ? undefined : t('settings.accounting.unmapped')}
                          onChange={(e) => edit(a, { name: e.target.value })}
                          slotProps={{
                            htmlInput: { 'aria-label': label(t('settings.accounting.accountName')), maxLength: MAX.name },
                            input: {
                              endAdornment: v.name !== a.defaultName && (
                                <InputAdornment position="end">
                                  <Tooltip title={t('settings.accounting.useDefault')}>
                                    <IconButton size="small" aria-label={label(t('settings.accounting.useDefault'))} onClick={() => edit(a, { name: a.defaultName })}>
                                      <RestartAltIcon fontSize="small" />
                                    </IconButton>
                                  </Tooltip>
                                </InputAdornment>
                              ),
                            },
                          }}
                        />
                      </TableCell>
                      <TableCell>
                        <TextField
                          size="small"
                          value={v.code}
                          onChange={(e) => edit(a, { code: e.target.value })}
                          slotProps={{ htmlInput: { 'aria-label': label(t('settings.accounting.code')), maxLength: MAX.code } }}
                        />
                      </TableCell>
                      <TableCell>
                        <TextField
                          size="small"
                          fullWidth
                          value={v.note}
                          onChange={(e) => edit(a, { note: e.target.value })}
                          slotProps={{ htmlInput: { 'aria-label': label(t('settings.accounting.note')), maxLength: MAX.note } }}
                        />
                      </TableCell>
                    </TableRow>
                  );
                })}
              </TableBody>
            ))}
          </Table>
        </TableContainer>
      </Paper>

      <Paper variant="outlined" sx={{ p: 2 }}>
        <Typography variant="h6">{t('settings.accounting.departmentsTitle')}</Typography>
        <Typography variant="body2" color="text.secondary" sx={{ mb: 2, maxWidth: 800 }}>{t('settings.accounting.departmentsHelp')}</Typography>
        <Stack spacing={1.5} sx={{ maxWidth: 640 }}>
          {chart.departments.map((d) => (
            <Stack key={d.departmentId} direction={{ xs: 'column', sm: 'row' }} spacing={1} alignItems={{ sm: 'center' }}>
              <Box sx={{ flex: 1 }}>
                {d.name}
                {!d.isActive && <Chip size="small" label={t('settings.accounting.archived')} sx={{ ml: 1 }} />}
              </Box>
              <SelectField
                size="small"
                label={`${d.name}: ${t('settings.accounting.postsTo')}`}
                value={posts[d.departmentId] ?? d.account}
                onChange={(e) => {
                  const account = e.target.value as string;
                  setPosts(({ [d.departmentId]: _, ...rest }) => (account === d.account ? rest : { ...rest, [d.departmentId]: account }));
                }}
                sx={{ width: { xs: '100%', sm: 340 } }}
              >
                {chart.departmentTargets.map((account) => (
                  <MenuItem key={account} value={account}>{nameOf(account)}</MenuItem>
                ))}
              </SelectField>
            </Stack>
          ))}
        </Stack>
      </Paper>
      {save.error && <Alert severity="error">{(save.error as Error).message}</Alert>}
      {saveBar}
    </Stack>
  );
}
