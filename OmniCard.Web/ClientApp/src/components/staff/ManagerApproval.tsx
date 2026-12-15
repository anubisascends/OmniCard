import { createContext, useCallback, useContext, useRef, useState, type ReactNode } from 'react';
import { useMutation, useQuery } from '@tanstack/react-query';
import { Button, CircularProgress, Dialog, DialogActions, DialogContent, DialogTitle, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { api, approvalNeeded, attachApproval } from '../../api/client';
import { usePermissions } from '../../context/usePermissions';
import { PinPad } from './PinPad';

type Run = <T>(action: () => Promise<T>) => Promise<T>;

const ApprovalContext = createContext<Run | null>(null);

interface Pending {
  permission: string;
  resolve: (token: string | null) => void;
}

/**
 * Manager approval at a register. `useManagerApproval()` returns `withApproval(action)`: when the action is refused
 * with a permission a manager could approve, and this browser is a register, it asks for a manager's PIN and sends the
 * action again with their approval. Anywhere else the refusal comes through as it was.
 */
export function ApprovalProvider({ children }: { children: ReactNode }) {
  const auth = useQuery({ queryKey: ['auth-status'], queryFn: api.authStatus });
  const atRegister = !!auth.data?.register;
  const [pending, setPending] = useState<Pending | null>(null);
  const atRegisterRef = useRef(atRegister);
  atRegisterRef.current = atRegister;

  const run = useCallback<Run>(async (action) => {
    for (;;) {
      try {
        return await action();
      } catch (error) {
        const permission = approvalNeeded(error);
        if (!permission || !atRegisterRef.current) throw error;
        const token = await new Promise<string | null>((resolve) => setPending({ permission, resolve }));
        if (!token) throw error;
        attachApproval(token);
      }
    }
  }, []);

  const close = (token: string | null) => {
    pending?.resolve(token);
    setPending(null);
  };

  return (
    <ApprovalContext.Provider value={run}>
      {children}
      {pending && <ApprovalDialog permission={pending.permission} onDone={close} />}
    </ApprovalContext.Provider>
  );
}

/** Runs an action, asking a manager to approve it at a register when the cashier may not do it alone. */
export function useManagerApproval(): Run {
  const run = useContext(ApprovalContext);
  return run ?? ((action) => action());
}

function ApprovalDialog({ permission, onDone }: { permission: string; onDone: (token: string | null) => void }) {
  const { t } = useTranslation();
  const approvers = useQuery({ queryKey: ['approvers', permission], queryFn: () => api.approvers(permission) });
  const approve = useMutation({
    mutationFn: ({ userId, pin }: { userId: number; pin: string }) => api.approve(permission, userId, pin),
    onSuccess: (result) => onDone(result.token),
  });
  const what = t(`staff.approval.what.${permission.replace(/\./g, '_')}`, { defaultValue: permission });

  return (
    <Dialog open onClose={() => onDone(null)} fullWidth maxWidth="sm">
      <DialogTitle>{t('staff.approval.title')}</DialogTitle>
      <DialogContent>
        <Typography sx={{ mb: 2 }}>{t('staff.approval.intro', { what })}</Typography>
        {approvers.isLoading ? (
          <CircularProgress />
        ) : (
          <PinPad
            people={approvers.data ?? []}
            busy={approve.isPending}
            error={approvers.error ? (approvers.error as Error).message : approve.error ? (approve.error as Error).message : null}
            emptyText={t('staff.approval.nobody')}
            onSubmit={(userId, pin) => approve.mutate({ userId, pin })}
          />
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={() => onDone(null)}>{t('common.actions.cancel')}</Button>
      </DialogActions>
    </Dialog>
  );
}

/** What a manager can approve at a register (the server's `StaffApprovalService.Approvable`). */
const APPROVABLE = ['sales.counter.price', 'sales.counter.discount', 'sales.counter.largediscount', 'sales.counter.refund'];

/**
 * `canOrAsk(permission)`: whether the UI should offer something — the user holds the permission, or this browser is a
 * register and a manager could approve it (the server then asks; see `useManagerApproval`).
 */
export function useCanOrAsk() {
  const auth = useQuery({ queryKey: ['auth-status'], queryFn: api.authStatus });
  const { can } = usePermissions();
  const atRegister = !!auth.data?.register;
  return {
    atRegister,
    canOrAsk: (permission: string) => can(permission) || (atRegister && APPROVABLE.includes(permission)),
  };
}
