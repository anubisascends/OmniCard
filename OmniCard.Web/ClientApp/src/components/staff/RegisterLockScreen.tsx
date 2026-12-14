import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, CircularProgress, Container, Paper, Stack, Typography } from '@mui/material';
import LockIcon from '@mui/icons-material/Lock';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import { PinPad } from './PinPad';

/**
 * The sign-in screen of a register: tap your name and type your PIN. A PIN signs in to the counter only;
 * "Sign in with a password" shows the normal sign-in for everything else.
 */
export function RegisterLockScreen({ onPassword }: { onPassword: () => void }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const lock = useQuery({ queryKey: ['register-lock'], queryFn: api.registerLock, refetchInterval: 60_000 });
  const login = useMutation({
    mutationFn: ({ userId, pin }: { userId: number; pin: string }) => api.pinLogin(userId, pin),
    // The shell then keeps a PIN sign-in on the counter (it reaches nothing else).
    onSuccess: (status) => qc.setQueryData(['auth-status'], status),
  });

  return (
    <Container maxWidth="sm" sx={{ display: 'grid', placeItems: 'center', minHeight: '100vh' }}>
      <Paper sx={{ p: 4, width: '100%' }}>
        <Stack spacing={3} alignItems="center">
          <Stack direction="row" spacing={1} alignItems="center">
            <LockIcon color="action" />
            <Typography variant="h5">{lock.data?.register.name ?? t('staff.lock.title')}</Typography>
          </Stack>
          {lock.isLoading ? (
            <CircularProgress />
          ) : (
            <PinPad
              people={lock.data?.cashiers ?? []}
              busy={login.isPending}
              error={login.error ? (login.error as Error).message : null}
              emptyText={t('staff.lock.noCashiers')}
              onSubmit={(userId, pin) => login.mutate({ userId, pin })}
            />
          )}
          <Button onClick={onPassword}>{t('staff.lock.usePassword')}</Button>
        </Stack>
      </Paper>
    </Container>
  );
}
