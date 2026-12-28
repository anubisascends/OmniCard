import { useState, type ReactNode } from 'react';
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
  FormControlLabel,
  FormHelperText,
  MenuItem,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { EventRepeat, EventSettingsDto, ProductDto, StoreEventDto, StoreEventType } from '../../api/types';
import { usePermissions } from '../../context/usePermissions';
import { useSite } from '../../context/SiteContext';
import { blankEvent, EVENT_TYPES, formOf, formProblem, MAX_DATES, moveStart, REPEATS, requestOf, type EventForm } from '../../lib/events';
import { useIsPhone } from '../../lib/responsive';
import { GameSelector } from '../GameSelector';
import { SelectField } from '../SelectField';

/** Makes an event (blank, or like `event` with `duplicate`), or changes `event`. */
export function EventEditorDialog(props: {
  /** Where a new event goes. */
  siteId: number;
  event?: StoreEventDto;
  duplicate?: boolean;
  laterInSeries?: number;
  onClose: () => void;
  onSaved: (ids: number[]) => void;
}) {
  const settings = useQuery({ queryKey: ['event-settings'], queryFn: api.eventSettings });
  // The defaults are the form's first values, so it waits for them.
  return settings.data ? <Editor {...props} settings={settings.data} /> : null;
}

function Editor({
  siteId,
  event,
  duplicate = false,
  laterInSeries = 0,
  settings,
  onClose,
  onSaved,
}: Parameters<typeof EventEditorDialog>[0] & { settings: EventSettingsDto }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const isPhone = useIsPhone();
  const { sites, multiSite } = useSite();
  const { can } = usePermissions();
  const editing = event != null && !duplicate;
  const [form, setForm] = useState<EventForm>(() =>
    event ? formOf(event, duplicate) : blankEvent(siteId, { holdHours: settings.reservationHoldHours, sync: settings.googleConnected }),
  );
  const [following, setFollowing] = useState(false);
  const [tried, setTried] = useState(false);
  const change = (patch: Partial<EventForm>) => setForm((f) => ({ ...f, ...patch }));
  const problem = formProblem(form);

  const save = useMutation({
    mutationFn: async (publish: boolean): Promise<number[]> => {
      if (!editing) return api.eventCreate(requestOf(form, publish));
      const detail = await api.eventUpdate(event.id, requestOf(form), following);
      qc.setQueryData(['event', event.id], detail);
      return [event.id];
    },
    onSuccess: (ids) => {
      void qc.invalidateQueries({ queryKey: ['events'] });
      onSaved(ids);
    },
  });
  const submit = (publish: boolean) => {
    setTried(true);
    if (!problem) save.mutate(publish);
  };

  const wrong = (key: keyof EventForm, help?: string) => {
    const bad = tried && problem === key;
    return { error: bad, helperText: bad ? t(`events.editor.wrong.${key}`) : help };
  };
  const text = (key: 'maxSlots' | 'cutoff' | 'fee' | 'holdHours' | 'count', label: string, help?: string) => (
    <TextField
      fullWidth
      label={label}
      value={form[key]}
      onChange={(e) => change({ [key]: e.target.value })}
      {...wrong(key, help)}
      slotProps={{ htmlInput: { inputMode: key === 'fee' ? 'decimal' : 'numeric' } }}
    />
  );
  const tick = (key: 'unlimited' | 'enableWaitlist' | 'isTaxable' | 'syncToGoogle', label: string, disabled = false) => (
    <FormControlLabel
      control={<Checkbox checked={form[key]} disabled={disabled} onChange={(e) => change({ [key]: e.target.checked })} />}
      label={label}
    />
  );

  return (
    <Dialog open onClose={save.isPending ? undefined : onClose} fullWidth maxWidth="md" fullScreen={isPhone} aria-labelledby="event-editor">
      <DialogTitle id="event-editor">{t(editing ? 'events.editor.edit' : duplicate ? 'events.editor.duplicate' : 'events.editor.new')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <TextField
            autoFocus
            required
            label={t('events.editor.name')}
            value={form.title}
            onChange={(e) => change({ title: e.target.value })}
            {...wrong('title')}
            slotProps={{ htmlInput: { maxLength: 200 } }}
          />
          <Row>
            <SelectField fullWidth label={t('events.editor.type')} value={form.eventType} onChange={(e) => change({ eventType: e.target.value as StoreEventType })}>
              {EVENT_TYPES.map((type) => (
                <MenuItem key={type} value={type}>
                  {t(`events.types.${type}`)}
                </MenuItem>
              ))}
            </SelectField>
            <GameSelector
              fullWidth
              label={t('events.editor.game')}
              value={form.game}
              onChange={(game) => change({ game })}
              options={[{ value: '', label: t('events.editor.anyGame'), italic: true }]}
            />
            {multiSite && (
              <SelectField fullWidth label={t('events.columns.site')} value={form.siteId} onChange={(e) => change({ siteId: Number(e.target.value) })}>
                {sites
                  .filter((s) => s.access === 'Write' || s.id === form.siteId)
                  .map((s) => (
                    <MenuItem key={s.id} value={s.id}>
                      {s.name}
                    </MenuItem>
                  ))}
              </SelectField>
            )}
          </Row>
          <Row>
            <TextField
              fullWidth
              type="datetime-local"
              label={t('events.editor.starts')}
              value={form.starts}
              onChange={(e) => setForm((f) => moveStart(f, e.target.value))}
              {...wrong('starts')}
              slotProps={{ inputLabel: { shrink: true } }}
            />
            <TextField
              fullWidth
              type="datetime-local"
              label={t('events.editor.ends')}
              value={form.ends}
              onChange={(e) => change({ ends: e.target.value })}
              {...wrong('ends')}
              slotProps={{ inputLabel: { shrink: true } }}
            />
          </Row>
          <Typography variant="caption" color="text.secondary">
            {t('events.editor.zone', { zone: settings.timeZoneId ?? settings.serverTimeZone })}
          </Typography>

          {!editing && (
            <Row>
              <SelectField
                fullWidth
                label={t('events.editor.repeat')}
                value={form.repeat || 'never'}
                onChange={(e) => change({ repeat: e.target.value === 'never' ? '' : (e.target.value as EventRepeat) })}
              >
                {['never', ...REPEATS].map((r) => (
                  <MenuItem key={r} value={r}>
                    {t(`events.editor.repeats.${r}`)}
                  </MenuItem>
                ))}
              </SelectField>
              {form.repeat && (
                <SelectField
                  fullWidth
                  label={t('events.editor.endBy')}
                  value={form.repeatBy}
                  onChange={(e) => change({ repeatBy: e.target.value as 'count' | 'until' })}
                >
                  <MenuItem value="count">{t('events.editor.byCount')}</MenuItem>
                  <MenuItem value="until">{t('events.editor.byDay')}</MenuItem>
                </SelectField>
              )}
              {form.repeat &&
                (form.repeatBy === 'count' ? (
                  text('count', t('events.editor.count'), `≤ ${MAX_DATES}`)
                ) : (
                  <TextField
                    fullWidth
                    type="date"
                    label={t('events.editor.until')}
                    value={form.until}
                    onChange={(e) => change({ until: e.target.value })}
                    {...wrong('until')}
                    slotProps={{ inputLabel: { shrink: true } }}
                  />
                ))}
            </Row>
          )}

          <Heading>{t('events.editor.seats')}</Heading>
          {tick('unlimited', t('events.editor.unlimited'))}
          {!form.unlimited && (
            <>
              <Row>{text('maxSlots', t('events.editor.maxSlots'))}</Row>
              <div>
                {tick('enableWaitlist', t('events.editor.waitlist'))}
                <FormHelperText sx={{ mt: 0, ml: 4 }}>{t('events.editor.waitlistHelp')}</FormHelperText>
              </div>
            </>
          )}
          {text('cutoff', t('events.editor.cutoff'), t('events.editor.cutoffHelp'))}

          <Heading>{t('events.editor.money')}</Heading>
          <Row>
            {text('fee', t('events.editor.fee'), t('events.editor.feeHelp'))}
            {Number(form.fee) > 0 && text('holdHours', t('events.editor.hold'))}
          </Row>
          {Number(form.fee) > 0 && tick('isTaxable', t('events.editor.taxable'))}

          <TextField
            multiline
            minRows={2}
            label={t('events.editor.description')}
            helperText={t('events.editor.descriptionHelp')}
            value={form.description}
            onChange={(e) => change({ description: e.target.value })}
            slotProps={{ htmlInput: { maxLength: 4000 } }}
          />
          <TextField
            multiline
            minRows={2}
            label={t('events.editor.prizes')}
            helperText={t('events.editor.prizesHelp')}
            value={form.prizeNotes}
            onChange={(e) => change({ prizeNotes: e.target.value })}
            slotProps={{ htmlInput: { maxLength: 2000 } }}
          />
          {can('inventory.view') && <KitPicker value={form.kit} onChange={(kit) => change({ kit })} />}
          <div>
            {tick('syncToGoogle', t('events.editor.sync'), !settings.googleConnected && !form.syncToGoogle)}
            {!settings.googleConnected && <FormHelperText sx={{ mt: 0, ml: 4 }}>{t('events.editor.syncOff')}</FormHelperText>}
          </div>
          {editing && laterInSeries > 0 && (
            <FormControlLabel
              control={<Checkbox checked={following} onChange={(e) => setFollowing(e.target.checked)} />}
              label={t('events.editor.following', { count: laterInSeries })}
            />
          )}
          {save.isError && <Alert severity="error">{save.error.message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={save.isPending}>
          {t('common.actions.cancel')}
        </Button>
        {editing ? (
          <Button variant="contained" disabled={save.isPending} onClick={() => submit(false)}>
            {t('events.editor.save')}
          </Button>
        ) : (
          <>
            <Button disabled={save.isPending} onClick={() => submit(false)}>
              {t('events.editor.saveDraft')}
            </Button>
            <Button variant="contained" disabled={save.isPending} onClick={() => submit(true)}>
              {t('events.editor.publish')}
            </Button>
          </>
        )}
      </DialogActions>
    </Dialog>
  );
}

const Row = ({ children }: { children: ReactNode }) => (
  <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
    {children}
  </Stack>
);
const Heading = ({ children }: { children: ReactNode }) => <Typography variant="subtitle2">{children}</Typography>;

/** The store product (a prerelease kit) every player gets one of. */
function KitPicker({ value, onChange }: { value: EventForm['kit']; onChange: (kit: EventForm['kit']) => void }) {
  const { t } = useTranslation();
  const [typed, setTyped] = useState(value?.name ?? '');
  const q = typed.trim();
  const products = useQuery({
    queryKey: ['event-kit-search', q],
    queryFn: () => api.inventoryProducts({ q }),
    enabled: q.length >= 2 && q !== value?.name,
  });
  const options: { id: number; name: string }[] = (products.data ?? []).slice(0, 50).map((p: ProductDto) => ({ id: p.id, name: p.name }));
  return (
    <Autocomplete
      options={value && !options.some((o) => o.id === value.id) ? [value, ...options] : options}
      value={value}
      onChange={(_, kit) => onChange(kit)}
      inputValue={typed}
      onInputChange={(_, v) => setTyped(v)}
      filterOptions={(x) => x}
      getOptionLabel={(o) => o.name}
      getOptionKey={(o) => o.id}
      isOptionEqualToValue={(a, b) => a.id === b.id}
      loading={products.isFetching}
      renderInput={(params) => <TextField {...params} label={t('events.editor.kit')} helperText={t('events.editor.kitHelp')} />}
    />
  );
}
