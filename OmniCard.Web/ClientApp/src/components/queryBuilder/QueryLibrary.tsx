import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Autocomplete,
  Button,
  Checkbox,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  FormControlLabel,
  IconButton,
  ListItemText,
  ListSubheader,
  Menu,
  MenuItem,
  Stack,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import AutoAwesomeIcon from '@mui/icons-material/AutoAwesome';
import BookmarkAddIcon from '@mui/icons-material/BookmarkAdd';
import BookmarksIcon from '@mui/icons-material/Bookmarks';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import HistoryIcon from '@mui/icons-material/History';
import { api } from '../../api/client';
import type { SavedSearchDto, SearchContext, SearchSchemaDto } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useFormatters } from '../../i18n/format';
import { templatesFor } from './templates';

const listKey = (context: SearchContext, game: string | undefined) => ['savedSearches', context, game ?? 'all'];

/**
 * The query builder's toolbar: starter templates, the user's and shared saved searches, recent searches,
 * and Save. Picking one loads it into the builder (replacing what's there); nothing is applied until
 * the user presses Apply.
 */
export function QueryLibrary({
  context,
  game,
  schema,
  query,
  onLoad,
}: {
  context: SearchContext;
  game: string | undefined;
  schema: SearchSchemaDto | undefined;
  query: string;
  onLoad: (query: string) => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const [menu, setMenu] = useState<{ kind: 'templates' | 'saved' | 'recent'; anchor: HTMLElement } | null>(null);
  const [saving, setSaving] = useState(false);

  const list = useQuery({
    queryKey: listKey(context, game),
    queryFn: () => api.savedSearches(context, game),
    staleTime: 60 * 1000,
  });
  const refresh = () => qc.invalidateQueries({ queryKey: listKey(context, game) });
  const remove = useMutation({ mutationFn: api.savedSearchDelete, onSuccess: refresh });
  const clearRecent = useMutation({ mutationFn: () => api.recentSearchClear(context, game), onSuccess: refresh });

  const templates = templatesFor(schema, game);
  const saved = list.data?.saved ?? [];
  const mine = saved.filter((s) => !s.shared);
  const shared = saved.filter((s) => s.shared);
  const recent = list.data?.recent ?? [];

  const pick = (q: string) => {
    setMenu(null);
    onLoad(q);
  };
  const open = (kind: 'templates' | 'saved' | 'recent') => (e: React.MouseEvent<HTMLElement>) =>
    setMenu({ kind, anchor: e.currentTarget });

  const savedItem = (s: SavedSearchDto) => (
    <MenuItem key={s.id} onClick={() => pick(s.query)} sx={{ alignItems: 'flex-start', maxWidth: 520 }}>
      <ListItemText
        primary={s.name}
        secondary={s.query}
        secondaryTypographyProps={{ sx: { fontFamily: 'monospace', whiteSpace: 'normal', wordBreak: 'break-word' } }}
      />
      {s.canEdit && (
        <Tooltip title={t('search.builder.library.delete')}>
          <IconButton
            size="small"
            edge="end"
            aria-label={t('search.builder.library.delete')}
            onClick={(e) => {
              e.stopPropagation();
              remove.mutate(s.id);
            }}
          >
            <DeleteOutlineIcon fontSize="small" />
          </IconButton>
        </Tooltip>
      )}
    </MenuItem>
  );

  return (
    <>
      <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap alignItems="center">
        <Button size="small" startIcon={<AutoAwesomeIcon />} onClick={open('templates')} disabled={templates.length === 0}>
          {t('search.builder.library.templates')}
        </Button>
        <Button size="small" startIcon={<BookmarksIcon />} onClick={open('saved')}>
          {t('search.builder.library.saved', { count: saved.length })}
        </Button>
        <Button size="small" startIcon={<HistoryIcon />} onClick={open('recent')} disabled={recent.length === 0}>
          {t('search.builder.library.recent')}
        </Button>
        <Button
          size="small"
          startIcon={<BookmarkAddIcon />}
          onClick={() => setSaving(true)}
          disabled={!query.trim()}
          sx={{ ml: 'auto' }}
        >
          {t('search.builder.library.save')}
        </Button>
      </Stack>
      {list.isError && (
        <Typography variant="caption" color="error.main">
          {(list.error as Error).message}
        </Typography>
      )}

      <Menu anchorEl={menu?.anchor} open={menu?.kind === 'templates'} onClose={() => setMenu(null)}>
        {templates.map((tpl) => {
          const q = tpl.query();
          return (
            <MenuItem key={tpl.id} onClick={() => pick(q)}>
              <ListItemText
                primary={t(`search.builder.templates.${tpl.id}`)}
                secondary={q}
                secondaryTypographyProps={{ sx: { fontFamily: 'monospace' } }}
              />
            </MenuItem>
          );
        })}
      </Menu>

      <Menu anchorEl={menu?.anchor} open={menu?.kind === 'saved'} onClose={() => setMenu(null)}>
        {saved.length === 0 && (
          <MenuItem disabled>
            <ListItemText primary={t('search.builder.library.noneSaved')} />
          </MenuItem>
        )}
        {mine.length > 0 && <ListSubheader>{t('search.builder.library.mine')}</ListSubheader>}
        {mine.map(savedItem)}
        {shared.length > 0 && <ListSubheader>{t('search.builder.library.shared')}</ListSubheader>}
        {shared.map(savedItem)}
      </Menu>

      <Menu anchorEl={menu?.anchor} open={menu?.kind === 'recent'} onClose={() => setMenu(null)}>
        {recent.map((r) => (
          <MenuItem key={r.id} onClick={() => pick(r.query)} sx={{ maxWidth: 520 }}>
            <ListItemText
              primary={r.query}
              secondary={fmt.dateTime(r.usedAt)}
              primaryTypographyProps={{ sx: { fontFamily: 'monospace', whiteSpace: 'normal', wordBreak: 'break-word' } }}
            />
          </MenuItem>
        ))}
        <Divider />
        <MenuItem
          onClick={() => {
            setMenu(null);
            clearRecent.mutate();
          }}
        >
          <ListItemText primary={t('search.builder.library.clearRecent')} />
        </MenuItem>
      </Menu>

      {saving && (
        <SaveSearchDialog
          context={context}
          game={game}
          query={query}
          existing={saved}
          onClose={() => setSaving(false)}
          onSaved={() => {
            setSaving(false);
            refresh();
          }}
        />
      )}
    </>
  );
}

/** Name the search (an existing name replaces that search); administrators may share it with everyone. */
function SaveSearchDialog({
  context,
  game,
  query,
  existing,
  onClose,
  onSaved,
}: {
  context: SearchContext;
  game: string | undefined;
  query: string;
  existing: SavedSearchDto[];
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useTranslation();
  const { isAdmin } = usePermissions();
  const [name, setName] = useState('');
  const [shared, setShared] = useState(false);
  const save = useMutation({
    mutationFn: () => api.savedSearchSave({ name: name.trim(), query: query.trim(), context, game, shared }),
    onSuccess: onSaved,
  });
  const ownNames = existing.filter((s) => s.shared === shared && s.canEdit).map((s) => s.name);
  const replacing = ownNames.some((n) => n.toLowerCase() === name.trim().toLowerCase());

  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="xs" onKeyDown={(e) => e.stopPropagation()}>
      <DialogTitle>{t('search.builder.library.saveTitle')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <Autocomplete
            freeSolo
            options={ownNames}
            inputValue={name}
            onInputChange={(_, v) => setName(v)}
            renderInput={(p) => (
              <TextField {...p} autoFocus label={t('common.labels.name')} inputProps={{ ...p.inputProps, maxLength: 100 }} />
            )}
          />
          <Typography variant="body2" sx={{ fontFamily: 'monospace', wordBreak: 'break-word' }}>
            {query}
          </Typography>
          {isAdmin && (
            <FormControlLabel
              control={<Checkbox checked={shared} onChange={(e) => setShared(e.target.checked)} />}
              label={t('search.builder.library.shareWithEveryone')}
            />
          )}
          {replacing && <Alert severity="info">{t('search.builder.library.replaces', { name: name.trim() })}</Alert>}
          {save.isError && <Alert severity="error">{(save.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={!name.trim() || save.isPending} onClick={() => save.mutate()}>
          {t('common.actions.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
