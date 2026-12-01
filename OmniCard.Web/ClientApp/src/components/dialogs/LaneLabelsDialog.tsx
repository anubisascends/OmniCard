import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useQuery } from '@tanstack/react-query';
import { Link as RouterLink } from 'react-router-dom';
import {
  Alert,
  Button,
  Checkbox,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  FormGroup,
  Link,
  MenuItem,
  Stack,
  Switch,
  TextField,
  Typography,
} from '@mui/material';
import { api } from '../../api/client';
import type { LocationSummaryDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { defaultLinkBase, isLocalOnlyBase } from '../../lib/labels/fields';
import { labelsPerSheet } from '../../lib/labels/sheet';
import { SelectField } from '../SelectField';
import { LINK_BASE_KEY, TEMPLATE_KEY, store, stored } from './PrintLabelsDialog';

/**
 * Prints one label per lane of a box split into lanes: the lane's name, the box's name, its game and a QR code
 * that opens the location narrowed to the lane. Uses a saved label template's sheet layout.
 */
export function LaneLabelsDialog({
  loc,
  initialLanes,
  onClose,
}: {
  loc: LocationSummaryDto;
  /** Lane names ticked at first (default: every lane). */
  initialLanes?: string[];
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const templates = useQuery({ queryKey: ['label-templates'], queryFn: api.labelTemplates });
  const games = useQuery({ queryKey: ['games'], queryFn: () => api.games() });
  const [templateId, setTemplateId] = useState<number | ''>('');
  const [picked, setPicked] = useState<Set<string>>(() => new Set(initialLanes ?? loc.lanes.map((l) => l.name)));
  const [skip, setSkip] = useState(0);
  const [outlines, setOutlines] = useState(false);
  const [linkBase, setLinkBase] = useState(() => stored(LINK_BASE_KEY) ?? defaultLinkBase());
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    const list = templates.data;
    if (!list?.length || (templateId !== '' && list.some((x) => x.id === templateId))) return;
    const last = Number(stored(TEMPLATE_KEY));
    setTemplateId(list.find((x) => x.id === last)?.id ?? list[0].id);
  }, [templates.data, templateId]);

  const template = templates.data?.find((x) => x.id === templateId) ?? null;
  const perSheet = template ? labelsPerSheet(template) : 1;
  const skipped = Math.min(skip, perSheet - 1);
  const lanes = loc.lanes.filter((l) => picked.has(l.name));
  const gameName = (id: string | null) => (id ? games.data?.find((g) => g.id === id)?.displayName ?? id : '');

  const create = async () => {
    if (!template) return;
    setBusy(true);
    setError(null);
    try {
      store(TEMPLATE_KEY, String(template.id));
      store(LINK_BASE_KEY, linkBase);
      const base = linkBase.replace(/\/+$/, '');
      const { renderLaneLabels } = await import('../../lib/labels/laneLabels');
      const { openPdf } = await import('../../lib/labels/render');
      const bytes = await renderLaneLabels({
        sheet: template,
        labels: lanes.map((l) => ({
          boxName: loc.name,
          laneName: l.name,
          gameName: gameName(l.game),
          url: `${base}/location/${loc.id}?lane=${encodeURIComponent(l.name)}`,
        })),
        skip: skipped,
        outlines,
        t,
      });
      openPdf(bytes, `${loc.name} lanes.pdf`);
      onClose();
    } catch (e) {
      setError(t('labels.printDialog.failed', { message: (e as Error).message }));
    } finally {
      setBusy(false);
    }
  };

  return (
    <Dialog open onClose={busy ? undefined : onClose} maxWidth="sm" fullWidth>
      <DialogTitle>{t('locations.lanes.labels.title', { name: loc.name })}</DialogTitle>
      <DialogContent>
        {templates.isLoading ? (
          <CircularProgress size={24} />
        ) : templates.error ? (
          <Alert severity="error">{(templates.error as Error).message}</Alert>
        ) : !templates.data?.length ? (
          <Alert severity="info">
            {t('labels.printDialog.noTemplates')}{' '}
            <Link component={RouterLink} to="/settings?tab=labels" onClick={onClose}>
              {t('labels.printDialog.createTemplate')}
            </Link>
          </Alert>
        ) : (
          <Stack spacing={2} sx={{ pt: 1 }}>
            <Typography variant="body2" color="text.secondary">
              {t('locations.lanes.labels.help')}
            </Typography>
            <SelectField
              label={t('locations.lanes.labels.sheet')}
              value={templateId}
              onChange={(e) => setTemplateId(Number(e.target.value))}
            >
              {templates.data.map((x) => (
                <MenuItem key={x.id} value={x.id}>
                  {x.name}
                </MenuItem>
              ))}
            </SelectField>
            <FormGroup row>
              {loc.lanes.map((l) => (
                <FormControlLabel
                  key={l.id}
                  control={
                    <Checkbox
                      checked={picked.has(l.name)}
                      onChange={(e) =>
                        setPicked((prev) => {
                          const next = new Set(prev);
                          if (e.target.checked) next.add(l.name);
                          else next.delete(l.name);
                          return next;
                        })
                      }
                    />
                  }
                  label={l.name}
                />
              ))}
            </FormGroup>
            <TextField
              type="number"
              label={t('labels.printDialog.skip')}
              value={skip}
              slotProps={{ htmlInput: { min: 0, max: perSheet - 1 } }}
              onChange={(e) => setSkip(Math.max(0, Math.min(perSheet - 1, Number.parseInt(e.target.value, 10) || 0)))}
              helperText={t('labels.printDialog.skipHelp', { position: fmt.number(skipped + 1) })}
              disabled={perSheet <= 1}
            />
            <FormControlLabel
              control={<Switch checked={outlines} onChange={(e) => setOutlines(e.target.checked)} />}
              label={t('labels.printDialog.outlines')}
            />
            <TextField
              label={t('labels.printDialog.linkBase')}
              value={linkBase}
              onChange={(e) => setLinkBase(e.target.value)}
              helperText={t('locations.lanes.labels.linkBaseHelp')}
            />
            {isLocalOnlyBase(linkBase) && <Alert severity="warning">{t('labels.printDialog.localOnly')}</Alert>}
            {error && <Alert severity="error">{error}</Alert>}
          </Stack>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={busy}>
          {t('common.actions.cancel')}
        </Button>
        <Button
          variant="contained"
          onClick={create}
          disabled={busy || !template || lanes.length === 0}
          startIcon={busy ? <CircularProgress size={16} color="inherit" /> : undefined}
        >
          {busy ? t('labels.printDialog.creating') : t('labels.printDialog.create')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
