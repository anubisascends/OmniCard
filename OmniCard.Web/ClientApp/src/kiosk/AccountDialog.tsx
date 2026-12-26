import { useEffect, useState, type ReactNode } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  AppBar,
  Box,
  Button,
  ButtonBase,
  Card,
  Chip,
  CircularProgress,
  Collapse,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  IconButton,
  MenuItem,
  Paper,
  Stack,
  Tab,
  Tabs,
  TextField,
  Toolbar,
  Typography,
} from '@mui/material';
import AccountCircleIcon from '@mui/icons-material/AccountCircle';
import CloseIcon from '@mui/icons-material/Close';
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutline';
import EditIcon from '@mui/icons-material/Edit';
import LogoutIcon from '@mui/icons-material/Logout';
import { useTranslation } from 'react-i18next';
import type { KioskAddressDto, KioskCatalogCardDto, KioskCustomerAccountDto, KioskWantDto } from '../api/types';
import { CardImage } from '../components/CardImage';
import { SelectField } from '../components/SelectField';
import { RewardLevelBadge } from '../components/rewards/RewardLevelBadge';
import { RewardProgress } from '../components/rewards/RewardProgress';
import { useFormatters } from '../i18n/format';
import { ACCOUNT_KEY, useKioskAccount, type AccountTab } from './accountContext';
import { PinField } from './PinField';
import { WantDialog } from './WantDialog';
import { kioskApi, KioskApiError } from './kioskApi';

/** The signed-in customer's account, over the whole screen: rewards, store credit, address and PIN, and their buy list. */
export function AccountDialog({
  tab,
  onTab,
  onClose,
  onLost,
}: {
  tab: AccountTab;
  onTab: (tab: AccountTab) => void;
  onClose: () => void;
  onLost: () => void;
}) {
  const { t } = useTranslation();
  const { account, signOut } = useKioskAccount();
  return (
    <Dialog fullScreen open onClose={onClose} aria-labelledby="kiosk-account">
      <AppBar position="sticky" color="default" elevation={1}>
        <Toolbar sx={{ gap: 2 }}>
          <AccountCircleIcon color="primary" />
          <Typography id="kiosk-account" variant="h5" component="h1" sx={{ flexGrow: 1 }} noWrap>
            {account ? t('kiosk.app.browse.greeting', { name: account.name }) : t('kiosk.app.account.mine')}
          </Typography>
          <Button color="warning" variant="contained" size="large" startIcon={<LogoutIcon />} onClick={signOut} sx={{ flexShrink: 0, whiteSpace: 'nowrap' }}>
            {t('kiosk.app.account.signOut')}
          </Button>
          <IconButton onClick={onClose} aria-label={t('common.actions.close')}>
            <CloseIcon />
          </IconButton>
        </Toolbar>
        <Tabs value={tab} onChange={(_, v: AccountTab) => onTab(v)} variant="fullWidth">
          <Tab value="account" label={t('kiosk.app.account.tabs.account')} />
          <Tab value="buyList" label={t('kiosk.app.account.tabs.buyList')} />
        </Tabs>
      </AppBar>
      <Box sx={{ p: 2, width: '100%', maxWidth: 1100, mx: 'auto' }}>
        {!account ? (
          <Box sx={{ display: 'grid', placeItems: 'center', py: 6 }}>
            <CircularProgress />
          </Box>
        ) : tab === 'account' ? (
          <Overview account={account} onLost={onLost} onBuyList={() => onTab('buyList')} />
        ) : (
          <BuyList account={account} onLost={onLost} />
        )}
      </Box>
    </Dialog>
  );
}

/** A mutation of the account: afterwards everything shown of it is read again; signed out meanwhile ends it. */
function useAccountChange<V, R>(mutationFn: (value: V) => Promise<R>, onLost: () => void, onDone?: () => void) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn,
    gcTime: 0, // what they typed (an address, a PIN) goes with the dialog
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: [ACCOUNT_KEY] });
      onDone?.();
    },
    onError: (err) => {
      if (err instanceof KioskApiError && err.code === 'signed-out') onLost();
    },
  });
}

// ── Account ───────────────────────────────────────────────────────────────────────────────────

function Panel({ title, action, children }: { title: string; action?: ReactNode; children: ReactNode }) {
  return (
    <Paper variant="outlined" component="section" aria-label={title} sx={{ p: 3 }}>
      <Stack direction="row" alignItems="center" sx={{ mb: 1.5 }}>
        <Typography variant="h6" component="h2" sx={{ flexGrow: 1 }}>
          {title}
        </Typography>
        {action}
      </Stack>
      {children}
    </Paper>
  );
}

function Overview({ account, onLost, onBuyList }: { account: KioskCustomerAccountDto; onLost: () => void; onBuyList: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [editing, setEditing] = useState(false);
  const [changingPin, setChangingPin] = useState(false);
  const { rewards } = account;
  const lines = addressLines(account.address);
  return (
    <Stack spacing={2}>
      {account.onHold > 0 && (
        <Alert severity="success" action={<Button color="inherit" onClick={onBuyList}>{t('kiosk.app.account.showList')}</Button>}>
          {t('kiosk.app.account.onHold', { count: account.onHold })}
        </Alert>
      )}
      {rewards && (
        <Panel title={t('kiosk.app.account.rewards')} action={rewards.level && <RewardLevelBadge level={rewards.level} size="medium" />}>
          <Typography variant="h3" component="p" gutterBottom>
            {t('kiosk.app.account.points', { count: rewards.points, points: fmt.number(rewards.points) })}
          </Typography>
          {rewards.next ? (
            <RewardProgress next={rewards.next} />
          ) : (
            rewards.level && <Typography color="text.secondary">{t('kiosk.app.account.topLevel')}</Typography>
          )}
        </Panel>
      )}
      <StoreCredit account={account} />
      <Panel
        title={t('kiosk.app.account.address')}
        action={
          account.canEditAddress && (
            <Button size="large" startIcon={<EditIcon />} onClick={() => setEditing(true)}>
              {t('kiosk.app.account.editAddress')}
            </Button>
          )
        }
      >
        {lines.length === 0 ? (
          <Typography color="text.secondary">{t('kiosk.app.account.noAddress')}</Typography>
        ) : (
          lines.map((line, i) => <Typography key={i}>{line}</Typography>)
        )}
      </Panel>
      <Box>
        <Button onClick={() => setChangingPin(true)}>{t('kiosk.app.account.changePin')}</Button>
      </Box>
      {editing && <AddressDialog address={account.address} onClose={() => setEditing(false)} onLost={onLost} />}
      {changingPin && <PinDialog onClose={() => setChangingPin(false)} onLost={onLost} />}
    </Stack>
  );
}

/** What the customer has to spend, and what made it so. Only shown: credit changes at the counter. */
function StoreCredit({ account }: { account: KioskCustomerAccountDto }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [open, setOpen] = useState(false);
  const history = account.storeCreditHistory;
  return (
    <Panel
      title={t('kiosk.app.account.credit.title')}
      action={
        history.length > 0 && (
          <Button size="large" aria-expanded={open} onClick={() => setOpen(!open)}>
            {t(open ? 'kiosk.app.account.credit.hide' : 'kiosk.app.account.credit.show')}
          </Button>
        )
      }
    >
      <Typography variant="h3" component="p">
        {fmt.money(account.storeCreditBalance)}
      </Typography>
      <Typography color="text.secondary">{t('kiosk.app.account.credit.body')}</Typography>
      <Collapse in={open} unmountOnExit>
        <Stack component="ul" divider={<Divider component="li" aria-hidden />} spacing={1} sx={{ listStyle: 'none', p: 0, m: 0, mt: 2 }}>
          {history.map((e, i) => (
            <Stack key={i} component="li" direction="row" spacing={2} alignItems="center">
              <Box sx={{ flexGrow: 1, minWidth: 0 }}>
                <Typography>
                  {[t(`kiosk.app.account.credit.types.${e.type}`), e.order && t('kiosk.app.account.credit.order', { order: e.order })]
                    .filter(Boolean)
                    .join(' · ')}
                </Typography>
                <Typography variant="body2" color="text.secondary">
                  {fmt.date(e.at)}
                </Typography>
              </Box>
              <Box sx={{ textAlign: 'right' }}>
                <Typography fontWeight={600} color={e.amount < 0 ? 'text.primary' : 'success.main'}>
                  {e.amount > 0 && '+'}
                  {fmt.money(e.amount)}
                </Typography>
                <Typography variant="body2" color="text.secondary">
                  {t('kiosk.app.account.credit.after', { amount: fmt.money(e.balanceAfter) })}
                </Typography>
              </Box>
            </Stack>
          ))}
        </Stack>
      </Collapse>
    </Panel>
  );
}

function addressLines(a: KioskAddressDto): string[] {
  const region = [a.state, a.postalCode].filter(Boolean).join(' ');
  return [a.addressLine1, a.addressLine2, [a.city, region].filter(Boolean).join(', '), a.country].filter((l): l is string => !!l);
}

function AddressDialog({ address, onClose, onLost }: { address: KioskAddressDto; onClose: () => void; onLost: () => void }) {
  const { t } = useTranslation();
  const [draft, setDraft] = useState(address);
  const save = useAccountChange(kioskApi.account.updateAddress, onLost, onClose);
  const field = (key: keyof KioskAddressDto, label: string, maxLength: number) => (
    <TextField
      fullWidth
      label={label}
      value={draft[key] ?? ''}
      onChange={(e) => setDraft({ ...draft, [key]: e.target.value })}
      inputProps={{ maxLength }}
      autoComplete="off"
    />
  );
  return (
    <Dialog open onClose={onClose} maxWidth="sm" fullWidth aria-labelledby="kiosk-address">
      <DialogTitle id="kiosk-address">{t('kiosk.app.account.editAddress')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          {field('addressLine1', t('sales.customers.addressLine1'), 120)}
          {field('addressLine2', t('sales.customers.addressLine2'), 120)}
          {field('city', t('common.labels.city'), 80)}
          <Stack direction="row" spacing={2}>
            {field('state', t('common.labels.state'), 60)}
            {field('postalCode', t('sales.customers.postalCode'), 20)}
          </Stack>
          {field('country', t('sales.customers.country'), 60)}
          {save.isError && <Alert severity="warning">{save.error.message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions sx={{ p: 2 }}>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button size="large" variant="contained" disabled={save.isPending} onClick={() => save.mutate(draft)}>
          {t('common.actions.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

function PinDialog({ onClose, onLost }: { onClose: () => void; onLost: () => void }) {
  const { t } = useTranslation();
  const [current, setCurrent] = useState('');
  const [next, setNext] = useState('');
  const [again, setAgain] = useState('');
  const save = useAccountChange(() => kioskApi.account.changePin(current, next), onLost);
  const differs = again !== '' && again !== next;
  if (save.isSuccess)
    return (
      <Dialog open onClose={onClose}>
        <DialogContent>
          <Alert severity="success">{t('kiosk.app.account.pinChanged')}</Alert>
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose}>{t('common.actions.ok')}</Button>
        </DialogActions>
      </Dialog>
    );
  return (
    <Dialog open onClose={onClose} maxWidth="xs" fullWidth aria-labelledby="kiosk-pin">
      <DialogTitle id="kiosk-pin">{t('kiosk.app.account.changePin')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <PinField label={t('kiosk.app.account.currentPin')} value={current} onChange={setCurrent} />
          <PinField label={t('kiosk.app.account.newPin')} value={next} onChange={setNext} helperText={t('kiosk.app.account.pinHelp')} />
          <PinField label={t('kiosk.app.account.repeatPin')} value={again} onChange={setAgain} />
          {differs && <Alert severity="info">{t('kiosk.app.account.pinDiffers')}</Alert>}
          {save.isError && <Alert severity="warning">{save.error.message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions sx={{ p: 2 }}>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button
          size="large"
          variant="contained"
          disabled={!current || next.length < 4 || again !== next || save.isPending}
          onClick={() => save.mutate(undefined)}
        >
          {t('common.actions.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

// ── Buy list ──────────────────────────────────────────────────────────────────────────────────

const STATUS_COLOR = { OnHold: 'success', Matched: 'info', Expired: 'default', Fulfilled: 'default', Active: 'primary' } as const;

function BuyList({ account, onLost }: { account: KioskCustomerAccountDto; onLost: () => void }) {
  const { t } = useTranslation();
  const list = useQuery({
    queryKey: [ACCOUNT_KEY, 'buy-list'],
    queryFn: () =>
      kioskApi.account.buyList().catch((err: unknown) => {
        if (err instanceof KioskApiError && err.code === 'signed-out') onLost();
        throw err;
      }),
  });
  const [editing, setEditing] = useState<KioskWantDto | null>(null);
  const [removing, setRemoving] = useState<KioskWantDto | null>(null);
  const remove = useAccountChange(kioskApi.account.removeWant, onLost, () => setRemoving(null));
  const full = account.buyListActive >= account.buyListMax;

  return (
    <Stack spacing={3}>
      <CatalogSearch full={full} max={account.buyListMax} onLost={onLost} />
      <Panel
        title={t('kiosk.app.account.list.title')}
        action={
          <Typography color="text.secondary">
            {t('kiosk.app.account.list.count', { count: account.buyListActive, max: account.buyListMax })}
          </Typography>
        }
      >
        {list.isLoading && <CircularProgress />}
        {list.isError && (
          <Alert severity="warning" action={<Button onClick={() => void list.refetch()}>{t('common.actions.retry')}</Button>}>
            {t('kiosk.app.error')}
          </Alert>
        )}
        {list.data?.length === 0 && <Typography color="text.secondary">{t('kiosk.app.account.list.empty')}</Typography>}
        <Stack component="ul" divider={<Divider component="li" aria-hidden />} spacing={2} sx={{ listStyle: 'none', p: 0, m: 0 }}>
          {list.data?.map((w) => (
            <WantRow key={w.id} want={w} onEdit={() => setEditing(w)} onRemove={() => setRemoving(w)} />
          ))}
        </Stack>
      </Panel>
      {editing && (
        <WantDialog card={editing} existing={editing} onClose={() => setEditing(null)} onSaved={() => setEditing(null)} onLost={onLost} />
      )}
      <Dialog
        open={removing !== null}
        onClose={() => {
          setRemoving(null);
          remove.reset();
        }}
      >
        <DialogContent>
          <Typography>
            {t(removing?.onHoldQuantity ? 'kiosk.app.account.list.removeHeld' : 'kiosk.app.account.list.removeConfirm', { name: removing?.name ?? '' })}
          </Typography>
          {remove.isError && <Alert severity="warning">{remove.error.message}</Alert>}
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setRemoving(null)}>{t('common.actions.cancel')}</Button>
          <Button color="error" variant="contained" disabled={remove.isPending} onClick={() => removing && remove.mutate(removing.id)}>
            {t('common.actions.remove')}
          </Button>
        </DialogActions>
      </Dialog>
    </Stack>
  );
}

function WantRow({ want, onEdit, onRemove }: { want: KioskWantDto; onEdit: () => void; onRemove: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const details = [
    want.matchSpecificity === 'ExactPrinting'
      ? t('kiosk.app.account.want.onlyThis', { printing: [want.setName || want.setCode, want.number && `#${want.number}`].filter(Boolean).join(' ') })
      : t('kiosk.app.account.want.anyPrinting'),
    want.finish !== 'Any' && t(`kiosk.app.account.want.finishes.${want.finish}`),
    want.minCondition && t('kiosk.app.account.want.orBetter', { condition: t(`common.conditions.${want.minCondition}`, { defaultValue: want.minCondition }) }),
    want.maxPrice != null && t('kiosk.app.account.want.upTo', { price: fmt.money(want.maxPrice) }),
  ].filter(Boolean);
  return (
    <Stack component="li" direction="row" spacing={2} alignItems="center">
      <CardImage src={want.imageUri ?? undefined} alt="" sx={{ width: 64, aspectRatio: '0.716', objectFit: 'contain', borderRadius: 0.5 }} />
      <Box sx={{ flexGrow: 1, minWidth: 0 }}>
        <Typography sx={{ fontWeight: 600 }}>{want.name}</Typography>
        <Typography variant="body2" color="text.secondary">
          {[want.gameName, ...details].join(' · ')}
        </Typography>
        {want.note && <Typography variant="body2">{want.note}</Typography>}
        <Stack direction="row" alignItems="center" sx={{ mt: 0.5, gap: 1, flexWrap: 'wrap' }}>
          <Chip size="small" color={STATUS_COLOR[want.status]} label={t(`kiosk.app.account.list.status.${want.status}`)} />
          <Typography variant="body2">
            {t('kiosk.app.account.list.had', { had: want.fulfilledQuantity, count: want.desiredQuantity })}
          </Typography>
        </Stack>
      </Box>
      {want.status !== 'Fulfilled' && (
        <>
          <IconButton onClick={onEdit} aria-label={t('kiosk.app.account.list.edit', { name: want.name })}>
            <EditIcon />
          </IconButton>
          <IconButton onClick={onRemove} aria-label={t('kiosk.app.account.list.remove', { name: want.name })}>
            <DeleteOutlineIcon />
          </IconButton>
        </>
      )}
    </Stack>
  );
}

/** Search every card there is, in stock or not, and tap one to ask for it. */
function CatalogSearch({ full, max, onLost }: { full: boolean; max: number; onLost: () => void }) {
  const { t } = useTranslation();
  const { want } = useKioskAccount();
  const [picked, setPicked] = useState('');
  const [text, setText] = useState('');
  const [asked, setAsked] = useState('');
  useEffect(() => {
    const timer = window.setTimeout(() => setAsked(text.trim()), 350);
    return () => window.clearTimeout(timer);
  }, [text]);
  const ended = (err: unknown): never => {
    if (err instanceof KioskApiError && err.code === 'signed-out') onLost();
    throw err;
  };
  const games = useQuery({ queryKey: [ACCOUNT_KEY, 'games'], queryFn: () => kioskApi.account.games().catch(ended), staleTime: Infinity });
  const game = picked || games.data?.[0]?.game || '';
  const cards = useQuery({
    queryKey: [ACCOUNT_KEY, 'cards', game, asked],
    enabled: game !== '' && asked.length >= 2 && !full,
    queryFn: () => kioskApi.account.cards(game, asked).catch(ended),
    staleTime: Infinity,
  });

  return (
    <Panel title={t('kiosk.app.account.find.title')}>
      {full ? (
        <Alert severity="info">{t('kiosk.app.account.find.full', { count: max })}</Alert>
      ) : (
        <Stack spacing={2}>
          <Typography color="text.secondary">{t('kiosk.app.account.find.body')}</Typography>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
            <SelectField label={t('common.labels.game')} value={game} onChange={(e) => setPicked(String(e.target.value))} sx={{ minWidth: 240 }}>
              {(games.data ?? []).map((g) => (
                <MenuItem key={g.game} value={g.game}>
                  {g.name}
                </MenuItem>
              ))}
            </SelectField>
            <TextField
              fullWidth
              label={t('kiosk.app.account.find.search')}
              value={text}
              onChange={(e) => setText(e.target.value)}
              inputProps={{ maxLength: 100 }}
              autoComplete="off"
            />
          </Stack>
          {cards.isFetching && <CircularProgress size={28} />}
          {cards.isError && <Alert severity="warning">{t('kiosk.app.error')}</Alert>}
          {cards.data?.length === 0 && <Typography color="text.secondary">{t('kiosk.app.browse.noResults')}</Typography>}
          {!!cards.data?.length && asked.length >= 2 && (
            <Box
              sx={{ display: 'grid', gap: 1.5, gridTemplateColumns: 'repeat(auto-fill, minmax(140px, 1fr))', maxHeight: '55vh', overflowY: 'auto' }}
            >
              {cards.data.map((c) => (
                <CatalogTile key={c.cardId} card={c} onPick={() => want(c)} />
              ))}
            </Box>
          )}
        </Stack>
      )}
    </Panel>
  );
}

function CatalogTile({ card, onPick }: { card: KioskCatalogCardDto; onPick: () => void }) {
  return (
    <Card variant="outlined">
      <ButtonBase onClick={onPick} sx={{ display: 'block', width: '100%', textAlign: 'left', p: 1 }}>
        <CardImage
          src={card.imageUri ?? undefined}
          alt=""
          wrapperSx={{ width: '100%' }}
          sx={{ width: '100%', aspectRatio: '0.716', objectFit: 'contain', borderRadius: 1 }}
        />
        <Typography variant="subtitle2" sx={{ mt: 0.5, lineHeight: 1.2 }}>
          {card.name}
        </Typography>
        <Typography variant="body2" color="text.secondary">
          {[card.setName || card.setCode, card.number && `#${card.number}`].filter(Boolean).join(' ')}
        </Typography>
      </ButtonBase>
    </Card>
  );
}
