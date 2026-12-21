import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery } from '@tanstack/react-query';
import {
  Alert,
  Button,
  Checkbox,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  FormGroup,
  LinearProgress,
  Stack,
  Switch,
  Typography,
} from '@mui/material';
import { api, ApiError } from '../api/client';
import { useEdition } from '../context/useEdition';
import { useUserPreference } from '../lib/userPreferences';

const ALL_DAYS = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
const DAILY_AT = '06:00';

/**
 * OmniCard Personal's first run: while no game has any card data, offer to download the catalogs of
 * the games the owner collects. Picking games saves the automatic update schedule (every day at 6:00,
 * or off) and starts it at once, so the download runs on the server whether or not this window stays
 * open. "Skip" or "Continue" puts it away for good (preference `personal.welcome`).
 */
export function PersonalWelcome() {
  const { isPersonal } = useEdition();
  // Wait for the saved preference: a new browser has no local copy, and must not flash the dialog at an
  // owner who already put it away.
  const [pref, setPref, prefLoaded] = useUserPreference('personal.welcome', { done: false });
  const summary = useQuery({
    queryKey: ['catalog-summary'],
    queryFn: api.catalogSummary,
    enabled: isPersonal && prefLoaded && !pref.done,
    staleTime: Infinity,
  });
  const empty = !!summary.data && summary.data.every((g) => g.setCount === 0);
  if (!isPersonal || !prefLoaded || pref.done || !empty || !summary.data) return null;
  return <WelcomeDialog games={summary.data} onClose={() => setPref({ done: true })} />;
}

function WelcomeDialog({
  games,
  onClose,
}: {
  games: { game: string; displayName: string }[];
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const [picked, setPicked] = useState<string[]>([]);
  const [keepUpdated, setKeepUpdated] = useState(true);

  const start = useMutation({
    mutationFn: async () => {
      await api.catalogSetSchedule({
        enabled: keepUpdated,
        times: [DAILY_AT],
        days: ALL_DAYS,
        games: picked,
        updateCards: true,
        updatePrices: true,
        // Sealed product prices are a shop's need; a first run stays quick (Settings ▸ Catalog data turns it on).
        updateSealed: false,
      });
      await api.catalogRunSchedule();
    },
  });
  const started = start.isSuccess;
  const status = useQuery({
    queryKey: ['catalog-status'],
    queryFn: api.catalogStatus,
    enabled: started,
    refetchInterval: 3000,
  });
  const running = status.data?.running;
  const nameOf = (id: string) => games.find((g) => g.game === id)?.displayName ?? id;

  const toggle = (game: string) =>
    setPicked((current) => (current.includes(game) ? current.filter((g) => g !== game) : [...current, game]));

  return (
    <Dialog open fullWidth maxWidth="sm">
      <DialogTitle>{t('settings.welcome.title')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2}>
          {!started ? (
            <>
              <Typography>{t('settings.welcome.intro')}</Typography>
              <Typography variant="subtitle2">{t('settings.welcome.pickGames')}</Typography>
              <FormGroup>
                {games.map((g) => (
                  <FormControlLabel
                    key={g.game}
                    control={<Checkbox checked={picked.includes(g.game)} onChange={() => toggle(g.game)} />}
                    label={g.displayName}
                  />
                ))}
              </FormGroup>
              <FormControlLabel
                control={<Switch checked={keepUpdated} onChange={(e) => setKeepUpdated(e.target.checked)} />}
                label={t('settings.welcome.keepUpdated', { time: DAILY_AT })}
              />
              <Typography variant="body2" color="text.secondary">
                {t('settings.welcome.later')}
              </Typography>
              {start.error && (
                <Alert severity="error">
                  {start.error instanceof ApiError || start.error instanceof Error
                    ? start.error.message
                    : String(start.error)}
                </Alert>
              )}
            </>
          ) : (
            <>
              <Typography>{t('settings.welcome.downloading')}</Typography>
              <LinearProgress />
              {running && (
                <Typography variant="body2" color="text.secondary">
                  {nameOf(running.game)}
                  {running.message ? ` — ${running.message}` : ''}
                </Typography>
              )}
              <Typography variant="body2" color="text.secondary">
                {t('settings.welcome.continueHint')}
              </Typography>
            </>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        {!started ? (
          <>
            <Button onClick={onClose}>{t('settings.welcome.skip')}</Button>
            <Button
              variant="contained"
              disabled={picked.length === 0 || start.isPending}
              onClick={() => start.mutate()}
            >
              {t('settings.welcome.download')}
            </Button>
          </>
        ) : (
          <Button variant="contained" onClick={onClose}>
            {t('settings.welcome.continue')}
          </Button>
        )}
      </DialogActions>
    </Dialog>
  );
}
