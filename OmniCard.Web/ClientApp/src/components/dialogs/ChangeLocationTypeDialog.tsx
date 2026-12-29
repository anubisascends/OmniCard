import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  Radio,
  RadioGroup,
  Stack,
  Tooltip,
  Typography,
} from '@mui/material';
import { api } from '../../api/client';

/**
 * Gives a location another type. Types that don't take what's in it now (or can't hold its lanes, or need a game) are
 * greyed out with the reason; one that would clear page positions or deck details asks first. The server checks it all
 * again when it's saved.
 */
export function ChangeLocationTypeDialog({
  loc,
  onClose,
  onSaved,
}: {
  loc: { id: number; name: string };
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useTranslation();
  const types = useQuery({
    queryKey: ['location-available-types', loc.id],
    queryFn: () => api.locationAvailableTypes(loc.id),
    gcTime: 0,
  });
  const current = types.data?.find((x) => x.isCurrent);
  const [choice, setChoice] = useState<number | null>(null);
  const [confirmed, setConfirmed] = useState(false);
  const picked = types.data?.find((x) => x.id === (choice ?? current?.id));
  const clears = picked?.clears ?? [];
  const save = useMutation({
    mutationFn: () => api.locationSetType(loc.id, picked!.id, confirmed),
    onSuccess: () => {
      onSaved();
      onClose();
    },
    // What's in the location changed since the dialog opened: show where it stands now.
    onError: () => types.refetch(),
  });

  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>{t('locations.changeType.title', { name: loc.name })}</DialogTitle>
      <DialogContent>
        {types.isLoading && <CircularProgress size={24} />}
        {types.error && <Alert severity="error">{(types.error as Error).message}</Alert>}
        <RadioGroup
          aria-label={t('common.labels.type')}
          value={picked?.id ?? ''}
          onChange={(e) => {
            setChoice(Number(e.target.value));
            setConfirmed(false);
            save.reset();
          }}
        >
          {(types.data ?? []).map((x) => (
            <Tooltip key={x.id} title={x.disabledReason ?? ''} placement="right">
              <Box sx={{ py: 0.25 }}>
                <FormControlLabel
                  value={x.id}
                  disabled={!x.isCompatible}
                  control={<Radio size="small" />}
                  label={x.isCurrent ? t('locations.changeType.current', { name: x.name }) : x.name}
                />
                {x.disabledReason && (
                  <Typography variant="caption" color="text.secondary" component="div" sx={{ ml: 4, mt: -0.75 }}>
                    {x.disabledReason}
                  </Typography>
                )}
              </Box>
            </Tooltip>
          ))}
        </RadioGroup>
        <Stack spacing={1} sx={{ mt: 1 }}>
          {clears.length > 0 && (
            <Alert severity="warning">
              {clears.map((c) => (
                <div key={c}>{t(`locations.changeType.clears.${c}`)}</div>
              ))}
              <FormControlLabel
                control={<Checkbox size="small" checked={confirmed} onChange={(e) => setConfirmed(e.target.checked)} />}
                label={t('locations.changeType.confirm')}
              />
            </Alert>
          )}
          {save.error && <Alert severity="error">{(save.error as Error).message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button
          variant="contained"
          disabled={!picked || picked.isCurrent || !picked.isCompatible || (clears.length > 0 && !confirmed) || save.isPending}
          onClick={() => save.mutate()}
        >
          {t('locations.changeType.button')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
