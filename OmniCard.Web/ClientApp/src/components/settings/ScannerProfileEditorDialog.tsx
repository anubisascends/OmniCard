import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation } from '@tanstack/react-query';
import {
  Alert,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  IconButton,
  MenuItem,
  Stack,
  Switch,
  TextField,
  Typography,
} from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import DeleteIcon from '@mui/icons-material/Delete';
import { api } from '../../api/client';
import type { ScannerProfileDto, ScannerProfileSaveRequest, ToneCurveDto } from '../../api/types';
import { SelectField } from '../SelectField';

/** Copy a profile into a new custom one, or edit a custom one. */
export type ScannerProfileEditorTarget = { copyOf: ScannerProfileDto } | { edit: ScannerProfileDto };

const NO_TONE = '__none';
const OWN_TONE = '__own';
const sameTone = (a: ToneCurveDto | null, b: ToneCurveDto | null) => JSON.stringify(a) === JSON.stringify(b);

/**
 * Custom scanner profile editor (admin). The numbers are the scanner's framing as the normalizer uses it:
 * where its image centre sits on the card, its scale, the resolution assumed when a file records none, and
 * how much of the card its scans cover (outside that range a scan is left alone). The colour correction is
 * taken whole from a profile that has one. A calibration screen that measures these from sample scans is
 * planned; until then they are entered by hand.
 */
export function ScannerProfileEditorDialog({
  target,
  profiles,
  onClose,
  onSaved,
}: {
  target: ScannerProfileEditorTarget;
  profiles: ScannerProfileDto[];
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useTranslation();
  const source = 'edit' in target ? target.edit : target.copyOf;
  const editingId = 'edit' in target ? target.edit.id : null;
  const c = source.calibration;

  const [name, setName] = useState(
    editingId ? source.name : t('settings.scannerProfiles.editor.copyName', { name: source.name }),
  );
  const [software, setSoftware] = useState(source.software ?? '');
  const [isReference, setIsReference] = useState(c.isReference);
  const [numbers, setNumbers] = useState({
    centerOffsetXMm: String(c.centerOffsetXMm),
    centerOffsetYMm: String(c.centerOffsetYMm),
    stretchX: String(c.stretchX),
    stretchY: String(c.stretchY),
    defaultDpi: String(c.defaultDpi),
    minCoverage: String(c.minCoverage),
    maxCoverage: String(c.maxCoverage),
  });
  const [tone, setTone] = useState<ToneCurveDto | null>(c.tone);
  const [settings, setSettings] = useState(source.settings.map((s) => ({ ...s })));

  const toneSources = profiles.filter((p) => p.calibration.tone);
  const toneValue =
    tone == null ? NO_TONE : (toneSources.find((p) => sameTone(p.calibration.tone, tone))?.id ?? OWN_TONE);

  const save = useMutation({
    mutationFn: (body: ScannerProfileSaveRequest) =>
      editingId ? api.scannerProfileUpdate(editingId, body) : api.scannerProfileCreate(body),
    onSuccess: onSaved,
  });

  const [numberError, setNumberError] = useState(false);
  const num = (v: string) => (v.trim() === '' ? Number.NaN : Number(v));
  const submit = () => {
    const bad = !isReference && Object.values(numbers).some((v) => !Number.isFinite(num(v)));
    setNumberError(bad);
    if (bad) return;
    save.mutate({
      name,
      software: software.trim() || null,
      settings: settings.filter((s) => s.setting.trim() !== ''),
      calibration: {
        isReference,
        centerOffsetXMm: num(numbers.centerOffsetXMm),
        centerOffsetYMm: num(numbers.centerOffsetYMm),
        stretchX: num(numbers.stretchX),
        stretchY: num(numbers.stretchY),
        defaultDpi: Math.round(num(numbers.defaultDpi)),
        minCoverage: num(numbers.minCoverage),
        maxCoverage: num(numbers.maxCoverage),
        tone: isReference ? null : tone,
      },
    });
  };

  const numberField = (key: keyof typeof numbers, label: string, step: string) => (
    <TextField
      size="small"
      type="number"
      label={label}
      value={numbers[key]}
      disabled={isReference}
      onChange={(e) => setNumbers({ ...numbers, [key]: e.target.value })}
      inputProps={{ step }}
      sx={{ width: 190 }}
    />
  );

  return (
    <Dialog open onClose={onClose} maxWidth="md" fullWidth>
      <DialogTitle>
        {editingId ? t('settings.scannerProfiles.editor.editTitle') : t('settings.scannerProfiles.editor.copyTitle')}
      </DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <Stack direction="row" spacing={2} flexWrap="wrap" useFlexGap>
            <TextField
              size="small"
              label={t('settings.scannerProfiles.editor.name')}
              value={name}
              onChange={(e) => setName(e.target.value)}
              sx={{ flex: '1 1 240px' }}
              autoFocus
            />
            <TextField
              size="small"
              label={t('settings.scannerProfiles.editor.software')}
              value={software}
              onChange={(e) => setSoftware(e.target.value)}
              sx={{ flex: '1 1 240px' }}
            />
          </Stack>

          <FormControlLabel
            control={<Switch checked={isReference} onChange={(e) => setIsReference(e.target.checked)} />}
            label={t('settings.scannerProfiles.editor.isReference')}
          />
          <Typography variant="caption" color="text.secondary" sx={{ mt: '-8px !important' }}>
            {t('settings.scannerProfiles.editor.isReferenceHelp')}
          </Typography>

          <Stack direction="row" spacing={2} flexWrap="wrap" useFlexGap>
            {numberField('centerOffsetXMm', t('settings.scannerProfiles.editor.offsetX'), '0.01')}
            {numberField('centerOffsetYMm', t('settings.scannerProfiles.editor.offsetY'), '0.01')}
            {numberField('stretchX', t('settings.scannerProfiles.editor.stretchX'), '0.0001')}
            {numberField('stretchY', t('settings.scannerProfiles.editor.stretchY'), '0.0001')}
          </Stack>
          <Stack direction="row" spacing={2} flexWrap="wrap" useFlexGap>
            {numberField('defaultDpi', t('settings.scannerProfiles.editor.defaultDpi'), '1')}
            {numberField('minCoverage', t('settings.scannerProfiles.editor.minCoverage'), '0.01')}
            {numberField('maxCoverage', t('settings.scannerProfiles.editor.maxCoverage'), '0.01')}
            <SelectField
              size="small"
              label={t('settings.scannerProfiles.editor.colour')}
              value={toneValue}
              disabled={isReference}
              onChange={(e) => {
                const v = String(e.target.value);
                if (v === NO_TONE) setTone(null);
                else if (v !== OWN_TONE) setTone(toneSources.find((p) => p.id === v)?.calibration.tone ?? null);
              }}
              sx={{ minWidth: 220 }}
            >
              <MenuItem value={NO_TONE}>{t('settings.scannerProfiles.editor.colourNone')}</MenuItem>
              {toneValue === OWN_TONE && (
                <MenuItem value={OWN_TONE}>{t('settings.scannerProfiles.editor.colourOwn')}</MenuItem>
              )}
              {toneSources.map((p) => (
                <MenuItem key={p.id} value={p.id}>
                  {t('settings.scannerProfiles.editor.colourFrom', { name: p.name })}
                </MenuItem>
              ))}
            </SelectField>
          </Stack>
          <Typography variant="caption" color="text.secondary">
            {t('settings.scannerProfiles.editor.numbersHelp')}
          </Typography>

          <Typography variant="subtitle2">{t('settings.scannerProfiles.editor.settings')}</Typography>
          <Stack spacing={1}>
            {settings.map((line, i) => (
              <Stack key={i} direction="row" spacing={1} alignItems="center">
                <TextField
                  size="small"
                  label={t('settings.scannerProfiles.editor.setting')}
                  value={line.setting}
                  onChange={(e) =>
                    setSettings(settings.map((s, j) => (j === i ? { ...s, setting: e.target.value } : s)))
                  }
                  sx={{ flex: 1 }}
                />
                <TextField
                  size="small"
                  label={t('settings.scannerProfiles.editor.value')}
                  value={line.value}
                  onChange={(e) => setSettings(settings.map((s, j) => (j === i ? { ...s, value: e.target.value } : s)))}
                  sx={{ flex: 1 }}
                />
                <IconButton
                  size="small"
                  aria-label={t('common.actions.remove')}
                  onClick={() => setSettings(settings.filter((_, j) => j !== i))}
                >
                  <DeleteIcon fontSize="small" />
                </IconButton>
              </Stack>
            ))}
            <Button
              size="small"
              startIcon={<AddIcon />}
              onClick={() => setSettings([...settings, { setting: '', value: '' }])}
              sx={{ alignSelf: 'flex-start' }}
            >
              {t('settings.scannerProfiles.editor.addSetting')}
            </Button>
          </Stack>

          {numberError && <Alert severity="error">{t('settings.scannerProfiles.editor.notANumber')}</Alert>}
          {save.error && <Alert severity="error">{(save.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" onClick={submit} disabled={save.isPending || name.trim() === ''}>
          {t('common.actions.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
