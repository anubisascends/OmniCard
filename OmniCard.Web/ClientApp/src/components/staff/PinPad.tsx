import { useEffect, useState } from 'react';
import { Alert, Box, Button, Stack, Typography } from '@mui/material';
import BackspaceOutlinedIcon from '@mui/icons-material/BackspaceOutlined';
import { useTranslation } from 'react-i18next';
import type { PinPersonDto } from '../../api/types';

const MAX_PIN = 8;

/**
 * A PIN pad for a register: tap your name, then type your PIN on the keypad (or the keyboard) and press Enter.
 * Used to sign in at a register and for a manager to approve something.
 */
export function PinPad({
  people,
  busy,
  error,
  onSubmit,
  emptyText,
}: {
  people: PinPersonDto[];
  busy?: boolean;
  error?: string | null;
  onSubmit: (personId: number, pin: string) => void;
  emptyText: string;
}) {
  const { t } = useTranslation();
  const [person, setPerson] = useState<number | null>(people.length === 1 ? people[0].id : null);
  const [pin, setPin] = useState('');

  // A wrong PIN is cleared so the next try starts afresh.
  useEffect(() => {
    if (error) setPin('');
  }, [error]);

  const press = (digit: string) => setPin((p) => (p.length < MAX_PIN ? p + digit : p));
  const back = () => setPin((p) => p.slice(0, -1));
  const submit = () => {
    if (person != null && pin.length >= 4 && !busy) onSubmit(person, pin);
  };

  // The keyboard works too (a register with a keyboard, or a number pad).
  useEffect(() => {
    if (person == null) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.ctrlKey || e.metaKey || e.altKey) return;
      if (/^[0-9]$/.test(e.key)) {
        e.preventDefault();
        press(e.key);
      } else if (e.key === 'Backspace') {
        e.preventDefault();
        back();
      } else if (e.key === 'Enter') {
        e.preventDefault();
        submit();
      } else if (e.key === 'Escape') {
        setPin('');
      }
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  });

  if (people.length === 0) return <Alert severity="info">{emptyText}</Alert>;

  const chosen = people.find((p) => p.id === person);
  return (
    <Stack spacing={2} alignItems="center">
      <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, justifyContent: 'center' }}>
        {people.map((p) => (
          <Button
            key={p.id}
            variant={p.id === person ? 'contained' : 'outlined'}
            onClick={() => {
              setPerson(p.id);
              setPin('');
            }}
            sx={{ minWidth: 112, py: 1.25, textTransform: 'none', fontSize: '1rem' }}
          >
            {p.name}
          </Button>
        ))}
      </Box>

      {chosen ? (
        <>
          <Typography variant="body2" color="text.secondary">
            {t('staff.pinPad.enterFor', { name: chosen.name })}
          </Typography>
          <Box
            aria-label={t('staff.pinPad.pin')}
            role="status"
            sx={{ display: 'flex', gap: 1, minHeight: 28, alignItems: 'center' }}
          >
            {Array.from({ length: Math.max(4, pin.length) }).map((_, i) => (
              <Box
                key={i}
                sx={{
                  width: 16,
                  height: 16,
                  borderRadius: '50%',
                  border: 2,
                  borderColor: 'primary.main',
                  bgcolor: i < pin.length ? 'primary.main' : 'transparent',
                }}
              />
            ))}
          </Box>
          {error && (
            <Alert severity="error" sx={{ width: '100%' }}>
              {error}
            </Alert>
          )}
          <Box sx={{ display: 'grid', gridTemplateColumns: 'repeat(3, 72px)', gap: 1 }}>
            {['1', '2', '3', '4', '5', '6', '7', '8', '9'].map((d) => (
              <Button key={d} variant="outlined" onClick={() => press(d)} sx={{ height: 60, fontSize: '1.4rem' }} disabled={busy}>
                {d}
              </Button>
            ))}
            <Button variant="outlined" onClick={back} sx={{ height: 60 }} aria-label={t('staff.pinPad.backspace')} disabled={busy}>
              <BackspaceOutlinedIcon />
            </Button>
            <Button variant="outlined" onClick={() => press('0')} sx={{ height: 60, fontSize: '1.4rem' }} disabled={busy}>
              0
            </Button>
            <Button variant="contained" onClick={submit} sx={{ height: 60 }} disabled={busy || pin.length < 4}>
              {t('staff.pinPad.ok')}
            </Button>
          </Box>
        </>
      ) : (
        <Typography variant="body2" color="text.secondary">
          {t('staff.pinPad.pickName')}
        </Typography>
      )}
    </Stack>
  );
}
