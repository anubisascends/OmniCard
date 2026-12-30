import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link as RouterLink } from 'react-router-dom';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Button,
  Checkbox,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  FormGroup,
  FormHelperText,
  IconButton,
  Link,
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
import DeleteIcon from '@mui/icons-material/Delete';
import EditIcon from '@mui/icons-material/Edit';
import { api, ApiError } from '../../api/client';
import type { LocationTypeConflictDto, LocationTypeDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { LOCATION_DEPARTMENTS } from '../../lib/locationDepartments';
import { LOCATION_TYPES } from '../../lib/locationTypes';
import { useLocationTypes } from '../../lib/useLocationTypes';
import { SelectField } from '../SelectField';

/**
 * Settings ▸ Location types (admins): what the store's locations are called and which departments each type takes. The
 * five built-in types can be renamed but not deleted; a type made here behaves like the built-in one it's based on.
 * A department can't be refused while a location of the type holds it: the server lists those locations.
 */
export function LocationTypesCard() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const types = useLocationTypes();
  const [editing, setEditing] = useState<LocationTypeDto | 'new' | null>(null);
  const [deleting, setDeleting] = useState<LocationTypeDto | null>(null);
  const invalidate = () => {
    qc.invalidateQueries({ queryKey: ['location-types'] });
    qc.invalidateQueries({ queryKey: ['locations'] });
    qc.invalidateQueries({ queryKey: ['location'] });
  };
  const remove = useMutation({
    mutationFn: (id: number) => api.locationTypeDelete(id),
    onSuccess: () => {
      setDeleting(null);
      invalidate();
    },
  });

  return (
    <Paper variant="outlined" sx={{ p: 2, maxWidth: 980 }}>
      <Stack direction="row" alignItems="center" justifyContent="space-between" spacing={1} flexWrap="wrap">
        <Typography variant="h6">{t('settings.locationTypes.title')}</Typography>
        <Button variant="contained" size="small" onClick={() => setEditing('new')}>
          {t('settings.locationTypes.add')}
        </Button>
      </Stack>
      <Typography variant="body2" color="text.secondary" gutterBottom>
        {t('settings.locationTypes.description')}
      </Typography>
      {types.error && <Alert severity="error">{(types.error as Error).message}</Alert>}
      {types.isLoading ? (
        <CircularProgress size={24} sx={{ mt: 1 }} />
      ) : (
        <TableContainer>
          <Table size="small" sx={{ mt: 1 }}>
            <TableHead>
              <TableRow>
                <TableCell>{t('common.labels.name')}</TableCell>
                <TableCell>{t('settings.locationTypes.colBehaves')}</TableCell>
                <TableCell>{t('settings.locationTypes.colTakes')}</TableCell>
                <TableCell align="right">{t('settings.locationTypes.colLocations')}</TableCell>
                <TableCell align="right">{t('settings.users.colActions')}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {types.all.map((type) => {
                const cantDelete = type.isBuiltIn || type.locationCount > 0;
                return (
                  <TableRow key={type.id} sx={type.isActive ? undefined : { opacity: 0.6 }}>
                    <TableCell>
                      {type.name}
                      {type.isBuiltIn && (
                        <Tooltip title={t('settings.locationTypes.builtInTooltip')}>
                          <Chip label={t('settings.locationTypes.builtIn')} size="small" variant="outlined" sx={{ ml: 1 }} />
                        </Tooltip>
                      )}
                      {!type.isActive && <Chip label={t('settings.locationTypes.notOffered')} size="small" sx={{ ml: 1 }} />}
                    </TableCell>
                    <TableCell>{t(`locations.types.${type.kind}`)}</TableCell>
                    <TableCell>
                      {type.disallowedDepartments.length === 0 ? (
                        <Typography variant="body2" color="text.secondary">
                          {t('settings.locationTypes.takesEverything')}
                        </Typography>
                      ) : (
                        <Stack direction="row" gap={0.5} flexWrap="wrap" useFlexGap>
                          {LOCATION_DEPARTMENTS.filter((d) => !type.disallowedDepartments.includes(d)).map((d) => (
                            <Chip key={d} size="small" variant="outlined" label={t(`locations.departments.${d}`)} />
                          ))}
                        </Stack>
                      )}
                    </TableCell>
                    <TableCell align="right">{fmt.number(type.locationCount)}</TableCell>
                    <TableCell align="right" sx={{ whiteSpace: 'nowrap' }}>
                      <Tooltip title={t('common.actions.edit')}>
                        <IconButton
                          size="small"
                          aria-label={t('settings.locationTypes.editTitle', { name: type.name })}
                          onClick={() => setEditing(type)}
                        >
                          <EditIcon fontSize="small" />
                        </IconButton>
                      </Tooltip>
                      <Tooltip title={cantDelete ? t('settings.locationTypes.cantDelete') : t('common.actions.delete')}>
                        <span>
                          <IconButton
                            size="small"
                            color="error"
                            disabled={cantDelete}
                            aria-label={t('settings.locationTypes.deleteTitle', { name: type.name })}
                            onClick={() => {
                              remove.reset();
                              setDeleting(type);
                            }}
                          >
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
        </TableContainer>
      )}
      {editing && (
        <LocationTypeDialog
          type={editing === 'new' ? null : editing}
          onClose={() => setEditing(null)}
          onSaved={() => {
            setEditing(null);
            invalidate();
          }}
        />
      )}
      {deleting && (
        <Dialog open onClose={() => setDeleting(null)} maxWidth="xs" fullWidth>
          <DialogTitle>{t('settings.locationTypes.deleteTitle', { name: deleting.name })}</DialogTitle>
          <DialogContent>
            <Typography variant="body2">{t('settings.locationTypes.deleteBody')}</Typography>
            {remove.error && <Alert severity="error" sx={{ mt: 1 }}>{(remove.error as Error).message}</Alert>}
          </DialogContent>
          <DialogActions>
            <Button onClick={() => setDeleting(null)}>{t('common.actions.cancel')}</Button>
            <Button color="error" variant="contained" disabled={remove.isPending} onClick={() => remove.mutate(deleting.id)}>
              {t('common.actions.delete')}
            </Button>
          </DialogActions>
        </Dialog>
      )}
    </Paper>
  );
}

function LocationTypeDialog({
  type,
  onClose,
  onSaved,
}: {
  type: LocationTypeDto | null;
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useTranslation();
  const [name, setName] = useState(type?.name ?? '');
  const [kind, setKind] = useState(type?.kind ?? 'Box');
  const [refused, setRefused] = useState<string[]>(type?.disallowedDepartments ?? []);
  const [active, setActive] = useState(type?.isActive ?? true);
  const isBulk = type?.kind === 'Bulk';
  const takesNothing = refused.length === LOCATION_DEPARTMENTS.length;

  const save = useMutation({
    mutationFn: () => {
      const body = { name: name.trim(), kind, disallowedDepartments: refused, isActive: active };
      return type ? api.locationTypeUpdate(type.id, body) : api.locationTypeCreate(body);
    },
    onSuccess: onSaved,
  });
  const conflicts =
    save.error instanceof ApiError
      ? ((save.error.body as { conflicts?: LocationTypeConflictDto[] } | undefined)?.conflicts ?? [])
      : [];

  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>
        {type ? t('settings.locationTypes.editTitle', { name: type.name }) : t('settings.locationTypes.add')}
      </DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <TextField
            label={t('common.labels.name')}
            size="small"
            autoFocus
            required
            value={name}
            onChange={(e) => setName(e.target.value)}
            slotProps={{ htmlInput: { maxLength: 60 } }}
          />
          <SelectField
            size="small"
            label={t('settings.locationTypes.colBehaves')}
            value={kind}
            disabled={!!type}
            onChange={(e) => setKind(e.target.value)}
            helperText={type ? t('settings.locationTypes.kindFixed') : t('settings.locationTypes.kindHelp')}
          >
            {(isBulk ? [{ value: 'Bulk' }] : LOCATION_TYPES).map((k) => (
              <MenuItem key={k.value} value={k.value}>
                {t(`locations.types.${k.value}`)}
              </MenuItem>
            ))}
          </SelectField>
          <div>
            <Typography variant="subtitle2" id="location-type-takes">
              {t('settings.locationTypes.takes')}
            </Typography>
            <FormGroup row aria-labelledby="location-type-takes">
              {LOCATION_DEPARTMENTS.map((d) => (
                <FormControlLabel
                  key={d}
                  sx={{ width: { xs: '100%', sm: '48%' } }}
                  control={
                    <Checkbox
                      size="small"
                      disabled={isBulk}
                      checked={!refused.includes(d)}
                      onChange={(e) => setRefused((r) => (e.target.checked ? r.filter((x) => x !== d) : [...r, d]))}
                    />
                  }
                  label={t(`locations.departments.${d}`)}
                />
              ))}
            </FormGroup>
            <FormHelperText error={takesNothing}>
              {isBulk
                ? t('settings.locationTypes.bulkTakes')
                : takesNothing
                  ? t('settings.locationTypes.takesNothing')
                  : t('settings.locationTypes.takesHelp')}
            </FormHelperText>
          </div>
          {!isBulk && (
            <FormControlLabel
              control={<Switch checked={active} onChange={(e) => setActive(e.target.checked)} />}
              label={t('settings.locationTypes.offer')}
            />
          )}
          {save.error && (
            <Alert severity="error">
              {(save.error as Error).message}
              {conflicts.length > 0 && (
                <ul style={{ margin: '4px 0 0', paddingLeft: 20 }}>
                  {conflicts.map((c) => (
                    <li key={c.locationId}>
                      <Link component={RouterLink} to={`/location/${c.locationId}`} color="inherit">
                        {c.locationName}
                      </Link>
                      {': '}
                      {c.departments.map((d) => t(`locations.departments.${d}`)).join(', ')}
                    </li>
                  ))}
                </ul>
              )}
            </Alert>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={!name.trim() || takesNothing || save.isPending} onClick={() => save.mutate()}>
          {save.isPending ? t('common.states.saving') : t('common.actions.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
