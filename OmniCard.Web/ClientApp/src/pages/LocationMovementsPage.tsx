import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link as RouterLink } from 'react-router-dom';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Breadcrumbs,
  Button,
  Chip,
  CircularProgress,
  Divider,
  Drawer,
  IconButton,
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
  Tooltip,
  Typography,
} from '@mui/material';
import ArrowForwardIcon from '@mui/icons-material/ArrowForward';
import CloseIcon from '@mui/icons-material/Close';
import EditIcon from '@mui/icons-material/Edit';
import { api } from '../api/client';
import type { LocationMovementChangeDto, LocationMovementDto } from '../api/types';
import { LocationPickerField } from '../components/LocationPickerField';
import { SelectField } from '../components/SelectField';
import { EditMovementDialog } from '../components/locations/EditMovementDialog';
import { parseDay } from '../components/reports/reportDates';
import { usePermissions } from '../context/usePermissions';
import { useFormatters } from '../i18n/format';
import { LOCATION_DEPARTMENTS } from '../lib/locationDepartments';

/** Filter value for moves the server made itself. */
const SYSTEM = 0;

/** A picked day as the instant it starts here; `plusDays` 1 = when it ends. */
function startOfDay(day: string, plusDays = 0): string | undefined {
  if (!day) return undefined;
  const d = parseDay(day);
  d.setDate(d.getDate() + plusDays);
  return d.toISOString();
}

/**
 * Locations ▸ Location movements (admins): every transfer between locations and every new item put into one: who, when,
 * from, to and what. A row opens its item list and edit history. OmniCard Server can correct a movement; Personal only
 * shows them.
 */
export function LocationMovementsPage() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { isAdmin, isLoading } = usePermissions();
  const [userId, setUserId] = useState<number | ''>('');
  const [fromId, setFromId] = useState<number | null>(null);
  const [toId, setToId] = useState<number | null>(null);
  const [department, setDepartment] = useState('');
  const [itemText, setItemText] = useState('');
  const [item, setItem] = useState('');
  const [since, setSince] = useState('');
  const [until, setUntil] = useState('');
  const [page, setPage] = useState(0);
  const [pageSize, setPageSize] = useState(50);
  const [openId, setOpenId] = useState<number | null>(null);
  useEffect(() => {
    const timer = setTimeout(() => {
      setItem(itemText.trim());
      setPage(0);
    }, 250);
    return () => clearTimeout(timer);
  }, [itemText]);
  /** Any other filter change starts at the first page. */
  const filter =
    <T,>(set: (v: T) => void) =>
    (v: T) => {
      set(v);
      setPage(0);
    };

  const query = {
    userId: userId === '' ? undefined : userId,
    fromLocationId: fromId ?? undefined,
    toLocationId: toId ?? undefined,
    department: department || undefined,
    item: item || undefined,
    from: startOfDay(since),
    to: startOfDay(until, 1),
  };
  const users = useQuery({ queryKey: ['location-movement-users'], queryFn: api.locationMovementUsers, enabled: isAdmin });
  const list = useQuery({
    queryKey: ['location-movements', query, page, pageSize],
    queryFn: () => api.locationMovements({ ...query, page, pageSize }),
    placeholderData: keepPreviousData,
    enabled: isAdmin,
  });
  const filtered = Object.values(query).some((v) => v !== undefined);
  const clear = () => {
    setUserId('');
    setFromId(null);
    setToId(null);
    setDepartment('');
    setItemText('');
    setItem('');
    setSince('');
    setUntil('');
    setPage(0);
  };

  if (!isAdmin && !isLoading) return <Alert severity="warning">{t('common.noAccess')}</Alert>;

  return (
    <Stack spacing={2}>
      <Breadcrumbs>
        <Link component={RouterLink} to="/locations">
          {t('locations.title')}
        </Link>
        <Typography color="text.primary">{t('locations.movements.title')}</Typography>
      </Breadcrumbs>
      <Typography variant="h4" component="h1">
        {t('locations.movements.title')}
      </Typography>
      <Typography variant="body2" color="text.secondary">
        {t('locations.movements.help')}
      </Typography>
      <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap alignItems="center">
        <TextField
          size="small"
          label={t('locations.movements.filters.item')}
          value={itemText}
          onChange={(e) => setItemText(e.target.value)}
          sx={{ width: 200 }}
        />
        <SelectField
          size="small"
          label={t('locations.movements.filters.user')}
          value={userId}
          onChange={(e) => filter(setUserId)(e.target.value as number | '')}
          sx={{ width: 180 }}
        >
          <MenuItem value="">{t('locations.movements.filters.anyone')}</MenuItem>
          {(users.data ?? []).map((u) => (
            <MenuItem key={u.id ?? SYSTEM} value={u.id ?? SYSTEM}>
              {u.id == null ? t('locations.movements.system') : u.name}
            </MenuItem>
          ))}
        </SelectField>
        <LocationPickerField
          size="small"
          label={t('locations.movements.filters.from')}
          value={fromId}
          onChange={filter(setFromId)}
          clearable
          allowCreate={false}
          includeReadOnly
          sx={{ width: 200 }}
        />
        <LocationPickerField
          size="small"
          label={t('locations.movements.filters.to')}
          value={toId}
          onChange={filter(setToId)}
          clearable
          allowCreate={false}
          includeReadOnly
          sx={{ width: 200 }}
        />
        <SelectField
          size="small"
          label={t('locations.movements.filters.department')}
          value={department}
          onChange={(e) => filter(setDepartment)(e.target.value)}
          sx={{ width: 200 }}
        >
          <MenuItem value="">{t('locations.movements.filters.anyDepartment')}</MenuItem>
          {LOCATION_DEPARTMENTS.map((d) => (
            <MenuItem key={d} value={d}>
              {t(`locations.departments.${d}`)}
            </MenuItem>
          ))}
        </SelectField>
        <TextField
          size="small"
          type="date"
          label={t('locations.movements.filters.since')}
          value={since}
          onChange={(e) => filter(setSince)(e.target.value)}
          slotProps={{ inputLabel: { shrink: true } }}
        />
        <TextField
          size="small"
          type="date"
          label={t('locations.movements.filters.until')}
          value={until}
          onChange={(e) => filter(setUntil)(e.target.value)}
          slotProps={{ inputLabel: { shrink: true } }}
        />
        {filtered && <Button onClick={clear}>{t('locations.movements.filters.clear')}</Button>}
      </Stack>
      {list.isFetching && <LinearProgress />}
      {list.error && <Alert severity="error">{(list.error as Error).message}</Alert>}
      {list.data?.total === 0 && (
        <Alert severity="info">{filtered ? t('locations.movements.noMatches') : t('locations.movements.empty')}</Alert>
      )}
      {list.data && list.data.total > 0 && (
        <TableContainer component={Paper} variant="outlined">
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>{t('locations.movements.columns.when')}</TableCell>
                <TableCell>{t('locations.movements.columns.user')}</TableCell>
                <TableCell>{t('locations.movements.columns.from')}</TableCell>
                <TableCell>{t('locations.movements.columns.to')}</TableCell>
                <TableCell>{t('locations.movements.columns.items')}</TableCell>
                <TableCell align="right">{t('locations.movements.columns.copies')}</TableCell>
                <TableCell>{t('locations.movements.columns.how')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {list.data.items.map((m) => (
                <TableRow
                  key={m.id}
                  hover
                  tabIndex={0}
                  onClick={() => setOpenId(m.id)}
                  onKeyDown={(e) => e.key === 'Enter' && setOpenId(m.id)}
                  sx={{ cursor: 'pointer' }}
                >
                  <TableCell sx={{ whiteSpace: 'nowrap' }}>{fmt.dateTime(m.movedAt)}</TableCell>
                  <TableCell>{m.movedByUserId == null ? t('locations.movements.system') : m.movedByUserName}</TableCell>
                  <TableCell>
                    <FromName m={m} />
                  </TableCell>
                  <TableCell>{m.toLocationName ?? t('locations.movements.noLocation')}</TableCell>
                  <TableCell>
                    {m.preview.join(', ')}
                    {m.itemCount > m.preview.length &&
                      ` ${t('locations.movements.more', { countText: fmt.number(m.itemCount - m.preview.length) })}`}
                    {m.revision > 0 && (
                      <Tooltip title={m.lastEditReason ?? ''}>
                        <Chip size="small" color="info" variant="outlined" label={t('locations.movements.edited')} sx={{ ml: 1 }} />
                      </Tooltip>
                    )}
                  </TableCell>
                  <TableCell align="right">{fmt.number(m.totalQuantity)}</TableCell>
                  <TableCell>{t(`locations.movements.sources.${m.sourceAction}`, { defaultValue: m.sourceAction })}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
          <TablePagination
            component="div"
            count={list.data.total}
            page={page}
            rowsPerPage={pageSize}
            rowsPerPageOptions={[25, 50, 100, 200]}
            onPageChange={(_, p) => setPage(p)}
            onRowsPerPageChange={(e) => {
              setPageSize(Number(e.target.value));
              setPage(0);
            }}
          />
        </TableContainer>
      )}
      {openId != null && <MovementDrawer id={openId} onClose={() => setOpenId(null)} />}
    </Stack>
  );
}

function FromName({ m }: { m: LocationMovementDto }) {
  const { t } = useTranslation();
  return m.isNewStock ? (
    <Chip size="small" label={t('locations.movements.newStock')} />
  ) : (
    <>{m.fromLocationName ?? t('locations.movements.noLocation')}</>
  );
}

function MovementDrawer({ id, onClose }: { id: number; onClose: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const [editing, setEditing] = useState(false);
  const movement = useQuery({ queryKey: ['location-movement', id], queryFn: () => api.locationMovement(id) });
  const m = movement.data;
  const describe = (c: LocationMovementChangeDto) =>
    t(`locations.movements.changes.${c.kind}`, {
      item: c.item,
      before: fmt.number(c.before),
      after: fmt.number(c.after),
      from: c.from,
      to: c.to,
    });

  return (
    <Drawer anchor="right" open onClose={onClose}>
      <Stack spacing={2} sx={{ p: 2, width: { xs: '100vw', sm: 520 } }}>
        <Stack direction="row" alignItems="center" spacing={1}>
          <Typography variant="h6" component="h2" sx={{ flexGrow: 1 }}>
            {t('locations.movements.detailTitle', { id })}
          </Typography>
          {m?.canEdit && (
            <Button startIcon={<EditIcon />} onClick={() => setEditing(true)}>
              {t('locations.movements.edit.button')}
            </Button>
          )}
          <IconButton aria-label={t('common.actions.close')} onClick={onClose}>
            <CloseIcon />
          </IconButton>
        </Stack>
        {movement.isLoading && <CircularProgress />}
        {movement.error && <Alert severity="error">{(movement.error as Error).message}</Alert>}
        {m && (
          <>
            <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
              <FromName m={m} />
              <ArrowForwardIcon fontSize="small" color="action" />
              <Typography>{m.toLocationName ?? t('locations.movements.noLocation')}</Typography>
            </Stack>
            <Typography variant="body2" color="text.secondary">
              {[
                fmt.dateTime(m.movedAt),
                m.movedByUserId == null ? t('locations.movements.system') : m.movedByUserName,
                t(`locations.movements.sources.${m.sourceAction}`, { defaultValue: m.sourceAction }),
              ].join(' · ')}
            </Typography>
            {m.notes && <Typography variant="body2">{m.notes}</Typography>}
            {!m.canEdit && m.noEditReason && m.noEditReason !== 'edition' && (
              <Alert severity="info">{t(`locations.movements.noEdit.${m.noEditReason}`)}</Alert>
            )}
            <Table size="small">
              <TableHead>
                <TableRow>
                  <TableCell>{t('locations.movements.columns.item')}</TableCell>
                  <TableCell>{t('locations.movements.columns.department')}</TableCell>
                  <TableCell align="right">{t('locations.movements.columns.quantity')}</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {m.items.map((i) => (
                  <TableRow key={i.id} sx={i.isRemoved ? { '& td': { color: 'text.disabled', textDecoration: 'line-through' } } : undefined}>
                    <TableCell>
                      {i.itemType === 'Card' && i.lotId != null && !i.isRemoved ? (
                        <Link component={RouterLink} to={`/card/${i.lotId}`}>
                          {i.name}
                        </Link>
                      ) : (
                        i.name
                      )}
                      <Typography variant="caption" color="text.secondary" component="div">
                        {i.detail}
                      </Typography>
                    </TableCell>
                    <TableCell>{t(`locations.departments.${i.department}`)}</TableCell>
                    <TableCell align="right">{fmt.number(i.quantity)}</TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
            {m.edits.length > 0 && (
              <Box>
                <Typography variant="subtitle1" component="h3">
                  {t('locations.movements.history')}
                </Typography>
                {m.edits.map((e) => (
                  <Box key={e.id} sx={{ py: 1 }}>
                    <Divider sx={{ mb: 1 }} />
                    <Typography variant="caption" color="text.secondary">
                      {`${fmt.dateTime(e.editedAt)} · ${e.editedByUserName}`}
                    </Typography>
                    <Typography variant="body2">{e.reason}</Typography>
                    {e.changes.map((c, i) => (
                      <Typography key={i} variant="body2" color="text.secondary">
                        {describe(c)}
                      </Typography>
                    ))}
                  </Box>
                ))}
              </Box>
            )}
          </>
        )}
      </Stack>
      {editing && m && (
        <EditMovementDialog
          movement={m}
          onClose={() => {
            setEditing(false);
            movement.refetch(); // someone else may have changed it
          }}
          onSaved={(updated) => {
            setEditing(false);
            qc.setQueryData(['location-movement', id], updated);
            // The correction moved stock, which nearly every list shows.
            qc.invalidateQueries();
          }}
        />
      )}
    </Drawer>
  );
}
