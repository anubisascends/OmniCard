import { useEffect, useMemo, useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  IconButton,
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
import EditIcon from '@mui/icons-material/Edit';
import { api } from '../../api/client';
import type { CatalogSetCodeDto } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useFormatters } from '../../i18n/format';
import { SelectField } from '../SelectField';

const needsAttention = (s: CatalogSetCodeDto) =>
  s.source !== 'Upstream' || s.overrideStatus !== null || s.sharedWith.length > 0;

const fold = (s: string) =>
  s
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .toLowerCase();

/**
 * Settings ▸ Catalog data ▸ Set codes: each catalog set's code from TCGplayer and the one OmniCard uses.
 * Admins can correct a wrong code; the correction remembers TCGplayer's code and stops applying once
 * TCGplayer changes it. Games with a built-in fix (Final Fantasy: the opus the card numbers print)
 * correct themselves. Saving applies at once and moves owned cards, default sets and saved searches along.
 */
export function SetCodesCard() {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const { isAdmin, can } = usePermissions();
  const games = useQuery({ queryKey: ['games'], queryFn: api.games });
  const [game, setGame] = useState('FinalFantasy');
  const [attentionOnly, setAttentionOnly] = useState(true);
  const [search, setSearch] = useState('');
  const [editing, setEditing] = useState<CatalogSetCodeDto | null>(null);
  const [applied, setApplied] = useState(false);

  const query = useQuery({ queryKey: ['catalog-set-codes', game], queryFn: () => api.catalogSetCodes(game) });
  const status = useQuery({ queryKey: ['catalog-status'], queryFn: api.catalogStatus });
  const running = status.data?.running;

  // A set-code pass changes the codes shown here; reload when a job for this game finishes.
  const lastFinished = status.data?.recent.find((j) => j.game === game)?.finishedAt;
  useEffect(() => {
    if (lastFinished) qc.invalidateQueries({ queryKey: ['catalog-set-codes', game] });
  }, [lastFinished, game, qc]);

  const applyNow = useMutation({
    mutationFn: () => api.catalogRefresh(game, 'setcodes'),
    onSuccess: () => {
      setApplied(true);
      qc.invalidateQueries({ queryKey: ['catalog-status'] });
    },
  });

  const sets = query.data?.sets ?? [];
  const visible = useMemo(() => {
    const needle = fold(search.trim());
    return sets.filter(
      (s) =>
        (!attentionOnly || needsAttention(s)) &&
        (!needle ||
          fold(s.setName).includes(needle) ||
          fold(s.setCode).includes(needle) ||
          fold(s.upstreamCode).includes(needle)),
    );
  }, [sets, attentionOnly, search]);

  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 900 }}>
      <Typography variant="h6" gutterBottom>
        {t('settings.setCodes.title')}
      </Typography>
      <Typography variant="body2" color="text.secondary" gutterBottom>
        {t('settings.setCodes.description')}
      </Typography>

      <Stack spacing={2} sx={{ mt: 1 }}>
        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap alignItems="center">
          <SelectField
            size="small"
            label={t('common.labels.game')}
            value={game}
            onChange={(e) => {
              setGame(e.target.value);
              setApplied(false);
            }}
            sx={{ minWidth: 180 }}
          >
            {games.data?.map((g) => (
              <MenuItem key={g.id} value={g.id}>
                {g.displayName}
              </MenuItem>
            ))}
          </SelectField>
          <TextField
            size="small"
            label={t('settings.setCodes.search')}
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />
          <FormControlLabel
            control={<Switch checked={attentionOnly} onChange={(e) => setAttentionOnly(e.target.checked)} />}
            label={t('settings.setCodes.attentionOnly')}
          />
          {query.data?.supported && can('catalog.refresh') && (
            <Tooltip title={t('settings.setCodes.applyNowHelp')}>
              <span>
                <Button variant="outlined" disabled={!!running || applyNow.isPending} onClick={() => applyNow.mutate()}>
                  {t('settings.setCodes.applyNow')}
                </Button>
              </span>
            </Tooltip>
          )}
        </Stack>

        {applied && <Alert severity="info">{t('settings.setCodes.applyStarted')}</Alert>}
        {applyNow.error && <Alert severity="error">{(applyNow.error as Error).message}</Alert>}
        {query.error && <Alert severity="error">{(query.error as Error).message}</Alert>}

        {query.data && !query.data.supported && (
          <Alert severity="info">{t('settings.setCodes.unsupported')}</Alert>
        )}
        {query.data?.supported && sets.length === 0 && (
          <Alert severity="info">{t('settings.setCodes.emptyCatalog')}</Alert>
        )}
        {query.data?.supported && sets.length > 0 && visible.length === 0 && (
          <Typography variant="body2" color="text.secondary">
            {attentionOnly && !search ? t('settings.setCodes.allGood') : t('settings.setCodes.noMatches')}
          </Typography>
        )}
        {!isAdmin && query.data?.supported && sets.length > 0 && (
          <Typography variant="caption" color="text.secondary">
            {t('settings.setCodes.adminOnly')}
          </Typography>
        )}

        {visible.length > 0 && (
          <TableContainer sx={{ maxHeight: 480 }}>
            <Table size="small" stickyHeader>
              <TableHead>
                <TableRow>
                  <TableCell>{t('settings.setCodes.columns.set')}</TableCell>
                  <TableCell>{t('settings.setCodes.columns.tcgplayer')}</TableCell>
                  <TableCell>{t('settings.setCodes.columns.omnicard')}</TableCell>
                  <TableCell>{t('settings.setCodes.columns.status')}</TableCell>
                  {isAdmin && <TableCell padding="checkbox" />}
                </TableRow>
              </TableHead>
              <TableBody>
                {visible.map((s) => (
                  <TableRow key={s.groupId} hover>
                    <TableCell>{s.setName}</TableCell>
                    <TableCell>{s.upstreamCode}</TableCell>
                    <TableCell sx={{ fontWeight: s.setCode !== s.upstreamCode ? 600 : undefined }}>{s.setCode}</TableCell>
                    <TableCell>
                      <StatusChips set={s} />
                    </TableCell>
                    {isAdmin && (
                      <TableCell padding="checkbox">
                        <Tooltip title={t('settings.setCodes.edit')}>
                          <IconButton size="small" onClick={() => setEditing(s)} aria-label={t('settings.setCodes.edit')}>
                            <EditIcon fontSize="small" />
                          </IconButton>
                        </Tooltip>
                      </TableCell>
                    )}
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </TableContainer>
        )}
      </Stack>

      {editing && (
        <SetCodeDialog
          game={game}
          set={editing}
          onClose={(saved) => {
            setEditing(null);
            if (saved) qc.invalidateQueries({ queryKey: ['catalog-status'] });
          }}
        />
      )}
    </Paper>
  );
}

function StatusChips({ set }: { set: CatalogSetCodeDto }) {
  const { t } = useTranslation();
  const chips: ReactNode[] = [];
  if (set.source === 'Automatic')
    chips.push(
      <Tooltip key="auto" title={t('settings.setCodes.status.automaticHelp', { code: set.automaticCode })}>
        <Chip size="small" color="info" label={t('settings.setCodes.status.automatic')} />
      </Tooltip>,
    );
  if (set.overrideStatus === 'Active')
    chips.push(
      <Tooltip key="ovr" title={set.overrideNote ?? ''}>
        <Chip
          size="small"
          color="primary"
          label={
            set.source === 'Upstream' ? t('settings.setCodes.status.pinned') : t('settings.setCodes.status.override')
          }
        />
      </Tooltip>,
    );
  if (set.overrideStatus === 'FixedUpstream')
    chips.push(
      <Chip key="fixed" size="small" color="success" label={t('settings.setCodes.status.fixedUpstream')} />,
    );
  if (set.overrideStatus === 'UpstreamChanged')
    chips.push(
      <Tooltip
        key="changed"
        title={t('settings.setCodes.status.upstreamChangedHelp', { code: set.overrideCode, now: set.upstreamCode })}
      >
        <Chip size="small" color="warning" label={t('settings.setCodes.status.upstreamChanged')} />
      </Tooltip>,
    );
  if (set.sharedWith.length > 0)
    chips.push(
      <Tooltip key="shared" title={set.sharedWith.join(', ')}>
        <Chip
          size="small"
          variant="outlined"
          color="warning"
          label={t('settings.setCodes.status.shared', { count: set.sharedWith.length })}
        />
      </Tooltip>,
    );
  return (
    <Stack direction="row" spacing={0.5} flexWrap="wrap" useFlexGap>
      {chips}
    </Stack>
  );
}

function SetCodeDialog({
  game,
  set,
  onClose,
}: {
  game: string;
  set: CatalogSetCodeDto;
  onClose: (saved: boolean) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const hasOverride = set.overrideStatus !== null;
  const [code, setCode] = useState(set.overrideCode ?? set.setCode);
  const [note, setNote] = useState(set.overrideNote ?? '');

  const onSaved = (data: Awaited<ReturnType<typeof api.catalogSetCodes>>) => {
    qc.setQueryData(['catalog-set-codes', game], data);
    onClose(true);
  };
  const save = useMutation({
    mutationFn: () => api.catalogSaveSetCode(game, set.groupId, code.trim(), note.trim() || null),
    onSuccess: onSaved,
  });
  const remove = useMutation({
    mutationFn: () => api.catalogRemoveSetCode(game, set.groupId),
    onSuccess: onSaved,
  });
  const busy = save.isPending || remove.isPending;
  const error = save.error ?? remove.error;

  return (
    <Dialog open onClose={() => !busy && onClose(false)} maxWidth="sm" fullWidth>
      <DialogTitle>{t('settings.setCodes.dialog.title', { set: set.setName })}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <Typography variant="body2">
            {t('settings.setCodes.dialog.tcgplayerCode', { code: set.upstreamCode })}
          </Typography>
          {set.automaticCode && (
            <Alert severity="info">{t('settings.setCodes.dialog.automatic', { code: set.automaticCode })}</Alert>
          )}
          {set.overrideStatus === 'FixedUpstream' && (
            <Alert severity="success">{t('settings.setCodes.dialog.fixedUpstream')}</Alert>
          )}
          {set.overrideStatus === 'UpstreamChanged' && (
            <Alert severity="warning">
              {t('settings.setCodes.dialog.upstreamChanged', { code: set.overrideCode, now: set.upstreamCode })}
            </Alert>
          )}
          <TextField
            autoFocus
            label={t('settings.setCodes.dialog.code')}
            value={code}
            onChange={(e) => setCode(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === 'Enter' && code.trim()) save.mutate();
            }}
            slotProps={{ htmlInput: { maxLength: 32 } }}
          />
          <TextField
            label={t('settings.setCodes.dialog.note')}
            value={note}
            onChange={(e) => setNote(e.target.value)}
            multiline
            minRows={2}
            slotProps={{ htmlInput: { maxLength: 500 } }}
          />
          {hasOverride && set.overrideAt && (
            <Typography variant="caption" color="text.secondary">
              {t('settings.setCodes.dialog.savedBy', {
                who: set.overrideBy ?? t('settings.setCodes.dialog.someone'),
                when: fmt.dateTime(set.overrideAt),
              })}
            </Typography>
          )}
          <Typography variant="caption" color="text.secondary">
            {t('settings.setCodes.dialog.help')}
          </Typography>
          {error && <Alert severity="error">{(error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        {hasOverride && (
          <Button color="inherit" disabled={busy} onClick={() => remove.mutate()} sx={{ mr: 'auto' }}>
            {t('settings.setCodes.dialog.remove')}
          </Button>
        )}
        <Button disabled={busy} onClick={() => onClose(false)}>
          {t('common.actions.cancel')}
        </Button>
        <Button variant="contained" disabled={busy || !code.trim()} onClick={() => save.mutate()}>
          {t('common.actions.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
