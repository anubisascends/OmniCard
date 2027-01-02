import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Badge,
  Box,
  Button,
  Card,
  CardContent,
  Checkbox,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  IconButton,
  Link,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  MenuItem,
  Tooltip,
  Typography,
} from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import EditIcon from '@mui/icons-material/Edit';
import RedeemIcon from '@mui/icons-material/Redeem';
import BookmarkAddedIcon from '@mui/icons-material/BookmarkAdded';
import PinIcon from '@mui/icons-material/Pin';
import WorkspacePremiumIcon from '@mui/icons-material/WorkspacePremium';
import { CustomerGiftsDialog } from '../components/inventory/CustomerGiftsDialog';
import DeleteIcon from '@mui/icons-material/Delete';
import Snackbar from '@mui/material/Snackbar';
import UploadFileIcon from '@mui/icons-material/UploadFile';
import { api, type CustomerFields } from '../api/client';
import type { CustomerDto, OrderDto, WorkflowLaneDto } from '../api/types';
import { OrderDetailDrawer } from '../components/dialogs/OrderDetailDrawer';
import { ImportOrdersDialog } from '../components/dialogs/ImportOrdersDialog';
import { useFormatters } from '../i18n/format';
import { usePermissions } from '../context/usePermissions';
import { KioskQueue } from '../components/kiosk/KioskQueue';
import { KioskPinDialog } from '../components/kiosk/KioskPinDialog';
import { StoreCreditDialog } from '../components/intake/StoreCreditDialog';
import { CustomerRewardsDialog } from '../components/rewards/CustomerRewardsDialog';
import { RewardLevelBadge } from '../components/rewards/RewardLevelBadge';
import { useRewardStatus } from '../components/rewards/useRewards';
import { ListingsTab } from '../components/sales/ListingsTab';
import { HoldsQueue } from '../components/customerHolds/HoldsQueue';
import { CustomerBuyListsSection } from '../components/customerHolds/CustomerBuyListsSection';
import { CustomerBuyListDialog } from '../components/customerHolds/CustomerBuyListDialog';
import { CardNexusBulkButtons, CardNexusCardChips } from '../components/cardnexus/CardNexusBoard';
import { CardNexusSection } from '../components/cardnexus/CardNexusSection';
import { CardNexusOffersSection } from '../components/cardnexus/CardNexusOffersSection';
import { CardNexusFinancialsSection } from '../components/cardnexus/CardNexusFinancialsSection';
import { CardNexusSyncButton } from '../components/cardnexus/CardNexusSyncButton';
import { EbayPayoutsSection } from '../components/ebay/EbayPayoutsSection';

import { SelectField } from '../components/SelectField';
import { useSite } from '../context/SiteContext';
import { useEdition } from '../context/useEdition';
import { SALES_SECTIONS } from '../components/nav/navConfig';
import { SectionHeading, useSectionRoute } from '../components/nav/useSectionRoute';

function laneOf(order: OrderDto, lanes: WorkflowLaneDto[]): string {
  const byKey = lanes.find((l) => l.key === order.stageKey);
  if (byKey) return byKey.key;
  const byBehavior = lanes.find((l) => l.behavior === order.status);
  return byBehavior?.key ?? lanes[0]?.key ?? '';
}

function CreateOrderDialog({ open, onClose, onCreated }: { open: boolean; onClose: () => void; onCreated: (id: number) => void }) {
  const { t } = useTranslation();
  const customers = useQuery({ queryKey: ['customers'], queryFn: api.customers, enabled: open });
  const [customerId, setCustomerId] = useState<number | ''>('');
  const [channel, setChannel] = useState('Manual');
  const [orderNumber, setOrderNumber] = useState('');
  // The site the order is made at: the top-bar site, else the default one (it moves to the site of its
  // first card anyway). Only sites the user can change are offered.
  const { siteId: pickedSite, sites, multiSite } = useSite();
  const writableSites = sites.filter((s) => s.access === 'Write');
  const fallbackSite = writableSites.find((s) => s.id === pickedSite)?.id ?? writableSites.find((s) => s.isDefault)?.id ?? '';
  const [siteChoice, setSiteChoice] = useState<number | ''>('');
  const siteId = siteChoice === '' ? fallbackSite : siteChoice;

  const create = useMutation({
    mutationFn: () =>
      api.orderCreate({
        customerId: customerId as number,
        channel,
        orderNumber: orderNumber || undefined,
        siteId: multiSite && siteId !== '' ? siteId : undefined,
      }),
    onSuccess: (o) => {
      setCustomerId('');
      setOrderNumber('');
      onCreated(o.id);
    },
  });

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>{t('sales.createOrder.title')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <SelectField
            label={t('sales.createOrder.customer')}
            required
            value={customerId}
            onChange={(e) => setCustomerId(e.target.value === '' ? '' : Number(e.target.value))}
          >
            {customers.data?.map((c) => (
              <MenuItem key={c.id} value={c.id}>{c.name}</MenuItem>
            ))}
          </SelectField>
          <SelectField label={t('common.labels.channel')} value={channel} onChange={(e) => setChannel(e.target.value)}>
            {['Manual', 'TcgPlayer', 'Ebay'].map((c) => (
              <MenuItem key={c} value={c}>{t(`common.channels.${c}`)}</MenuItem>
            ))}
          </SelectField>
          <TextField label={t('sales.createOrder.orderNumberOptional')} value={orderNumber} onChange={(e) => setOrderNumber(e.target.value)} />
          {multiSite && (
            <SelectField
              label={t('sales.createOrder.site')}
              value={siteId}
              onChange={(e) => setSiteChoice(e.target.value === '' ? '' : Number(e.target.value))}
              helperText={t('sales.createOrder.siteHelp')}
            >
              {writableSites.map((s) => (
                <MenuItem key={s.id} value={s.id}>{s.name}</MenuItem>
              ))}
            </SelectField>
          )}
          {create.error && <Typography color="error" variant="body2">{(create.error as Error).message}</Typography>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={customerId === '' || create.isPending} onClick={() => create.mutate()}>
          {create.isPending ? t('sales.createOrder.creating') : t('common.actions.create')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

function OrdersBoard() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { siteId, multiSite } = useSite();
  const lanesQuery = useQuery({ queryKey: ['order-lanes'], queryFn: api.orderLanes });
  const ordersQuery = useQuery({ queryKey: ['orders', siteId ?? null], queryFn: () => api.orders(siteId) });

  const setStatus = useMutation({
    mutationFn: ({ id, status, stageKey }: { id: number; status: string; stageKey: string }) =>
      api.orderSetStatus(id, status, stageKey),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['orders'] });
      qc.invalidateQueries({ queryKey: ['dashboard'] });
    },
  });

  const [dragId, setDragId] = useState<number | null>(null);
  // `?order=<id>` opens that order (a notification's link: an eBay order came in).
  const [searchParams, setSearchParams] = useSearchParams();
  const linkedOrder = Number(searchParams.get('order')) || null;
  const [openedOrderId, setDetailOrderId] = useState<number | null>(null);
  const detailOrderId = openedOrderId ?? linkedOrder;
  const closeDetail = () => {
    setDetailOrderId(null);
    if (searchParams.has('order')) {
      const next = new URLSearchParams(searchParams);
      next.delete('order');
      setSearchParams(next, { replace: true });
    }
  };
  const [createOpen, setCreateOpen] = useState(false);
  const [importOpen, setImportOpen] = useState(false);
  const [importResult, setImportResult] = useState<number | null>(null);

  if (lanesQuery.isLoading || ordersQuery.isLoading) return <CircularProgress />;
  const lanes = lanesQuery.data ?? [];
  const orders = ordersQuery.data ?? [];

  return (
    <Stack spacing={1.5} alignItems="flex-start">
      <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => setCreateOpen(true)}>
          {t('sales.orders.newOrder')}
        </Button>
        <Button variant="outlined" startIcon={<UploadFileIcon />} onClick={() => setImportOpen(true)}>
          {t('sales.orders.importCsv')}
        </Button>
        <CardNexusSyncButton siteId={siteId} />
        <CardNexusBulkButtons orders={orders} />
      </Stack>
      {/* On a phone each lane is most of the screen wide and the board snaps to it as you swipe. */}
      <Box
        sx={{
          display: 'flex',
          gap: 1.5,
          overflowX: 'auto',
          pb: 1,
          alignSelf: 'stretch',
          scrollSnapType: { xs: 'x mandatory', sm: 'none' },
        }}
      >
      {lanes.map((lane) => {
        const laneOrders = orders.filter((o) => laneOf(o, lanes) === lane.key);
        return (
          <Paper
            key={lane.key}
            variant="outlined"
            onDragOver={(e) => e.preventDefault()}
            onDrop={() => {
              if (dragId != null) {
                setStatus.mutate({ id: dragId, status: lane.behavior, stageKey: lane.key });
                setDragId(null);
              }
            }}
            sx={{
              minWidth: { xs: '82%', sm: 240 },
              width: { xs: '82%', sm: 240 },
              flexShrink: 0,
              p: 1,
              bgcolor: 'background.default',
              scrollSnapAlign: 'start',
            }}
          >
            <Stack direction="row" alignItems="center" spacing={1} sx={{ mb: 1 }}>
              <Box sx={{ width: 10, height: 10, borderRadius: '50%', bgcolor: lane.color }} />
              <Typography variant="subtitle2">{lane.name}</Typography>
              <Chip size="small" label={laneOrders.length} />
            </Stack>
            <Stack spacing={1}>
              {laneOrders.map((o) => (
                <Card
                  key={o.id}
                  draggable
                  onDragStart={() => setDragId(o.id)}
                  onClick={() => setDetailOrderId(o.id)}
                  sx={{ cursor: 'pointer', borderLeft: `4px solid ${lane.color}` }}
                >
                  <CardContent sx={{ p: 1.5, '&:last-child': { pb: 1.5 } }}>
                    <Typography variant="body2" fontWeight={600} noWrap>
                      {o.customerName ?? t('sales.orders.customerFallback', { id: o.customerId })}
                    </Typography>
                    <Typography variant="caption" color="text.secondary" display="block" noWrap>
                      {t(`common.channels.${o.channel}`, o.channel)}
                      {o.orderNumber ? ` · ${o.orderNumber}` : ''}
                    </Typography>
                    {multiSite && siteId === undefined && o.siteName && (
                      <Typography variant="caption" color="text.secondary" display="block" noWrap>
                        {o.siteName}
                      </Typography>
                    )}
                    <Stack direction="row" justifyContent="space-between" sx={{ mt: 0.5 }}>
                      <Typography variant="caption">{t('sales.orders.itemCount', { count: o.lineItemCount })}</Typography>
                      <Typography variant="caption" fontWeight={600}>
                        {fmt.money(
                          // A counter sale shows what the customer paid (after discounts, with tax).
                          o.channel === 'Counter'
                            ? o.lineTotal - (o.discountTotal ?? 0) + (o.pricesIncludeTax ? 0 : (o.taxTotal ?? 0)) + o.shippingChargedToBuyer
                            : o.lineTotal,
                        )}
                      </Typography>
                    </Stack>
                    {o.cardNexus && <CardNexusCardChips order={o.cardNexus} />}
                  </CardContent>
                </Card>
              ))}
            </Stack>
          </Paper>
        );
      })}
      </Box>
      <CreateOrderDialog
        open={createOpen}
        onClose={() => setCreateOpen(false)}
        onCreated={(id) => {
          setCreateOpen(false);
          qc.invalidateQueries({ queryKey: ['orders'] });
          setDetailOrderId(id);
        }}
      />
      <ImportOrdersDialog
        open={importOpen}
        onClose={() => setImportOpen(false)}
        onImported={(created) => setImportResult(created)}
      />
      <Snackbar
        open={importResult !== null}
        autoHideDuration={5000}
        onClose={() => setImportResult(null)}
        message={t('sales.orders.importResult', { count: importResult ?? 0 })}
      />
      <OrderDetailDrawer orderId={detailOrderId} onClose={closeDetail} />
    </Stack>
  );
}

const EMPTY_CUSTOMER: CustomerFields = {
  name: '', email: '', phone: '',
  addressLine1: '', addressLine2: '', city: '', state: '', postalCode: '', country: '',
};

function CustomerDialog({
  open,
  initial,
  onClose,
}: {
  open: boolean;
  initial: CustomerDto | null;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const { isPersonal } = useEdition();
  const [fields, setFields] = useState<CustomerFields>(EMPTY_CUSTOMER);

  // Reset the form whenever the dialog opens for a different customer (or for "new").
  const key = initial?.id ?? 'new';
  const [formKey, setFormKey] = useState<string | number>(key);
  if (open && formKey !== key) {
    setFormKey(key);
    setFields(
      initial
        ? {
            name: initial.name,
            email: initial.email ?? '',
            phone: initial.phone ?? '',
            addressLine1: initial.addressLine1 ?? '',
            addressLine2: initial.addressLine2 ?? '',
            city: initial.city ?? '',
            state: initial.state ?? '',
            postalCode: initial.postalCode ?? '',
            country: initial.country ?? '',
            taxExempt: initial.taxExempt ?? false,
          }
        : EMPTY_CUSTOMER,
    );
  }

  const save = useMutation({
    mutationFn: async () => {
      if (initial) await api.customerUpdate(initial.id, fields);
      else await api.customerCreate(fields);
    },
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['customers'] });
      onClose();
    },
  });

  const set = (k: keyof CustomerFields) => (e: React.ChangeEvent<HTMLInputElement>) =>
    setFields((f) => ({ ...f, [k]: e.target.value }));

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>{initial ? t('sales.customers.editCustomer') : t('sales.customers.newCustomer')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <TextField label={t('common.labels.name')} required value={fields.name} onChange={set('name')} autoFocus />
          <TextField label={t('common.labels.email')} value={fields.email ?? ''} onChange={set('email')} />
          <TextField label={t('common.labels.phone')} value={fields.phone ?? ''} onChange={set('phone')} />
          <TextField label={t('sales.customers.addressLine1')} value={fields.addressLine1 ?? ''} onChange={set('addressLine1')} fullWidth />
          <TextField label={t('sales.customers.addressLine2')} value={fields.addressLine2 ?? ''} onChange={set('addressLine2')} fullWidth />
          <Stack direction="row" spacing={2}>
            <TextField label={t('common.labels.city')} value={fields.city ?? ''} onChange={set('city')} fullWidth />
            <TextField label={t('common.labels.state')} value={fields.state ?? ''} onChange={set('state')} sx={{ width: 100 }} />
          </Stack>
          <Stack direction="row" spacing={2}>
            <TextField label={t('sales.customers.postalCode')} value={fields.postalCode ?? ''} onChange={set('postalCode')} sx={{ width: 140 }} />
            <TextField label={t('sales.customers.country')} value={fields.country ?? ''} onChange={set('country')} fullWidth />
          </Stack>
          {/* Only the counter charges tax, and the counter is Server-only. */}
          {!isPersonal && (
            <FormControlLabel
              control={
                <Checkbox
                  checked={!!fields.taxExempt}
                  onChange={(e) => setFields((f) => ({ ...f, taxExempt: e.target.checked }))}
                />
              }
              label={
                <Box>
                  <Typography variant="body2">{t('sales.customers.taxExempt')}</Typography>
                  <Typography variant="caption" color="text.secondary">
                    {t('sales.customers.taxExemptHint')}
                  </Typography>
                </Box>
              }
            />
          )}
          {save.error && <Typography color="error" variant="body2">{(save.error as Error).message}</Typography>}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button
          variant="contained"
          disabled={!fields.name.trim() || save.isPending}
          onClick={() => save.mutate()}
        >
          {save.isPending ? t('common.states.saving') : t('common.actions.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

function CustomersTable() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { data, isLoading } = useQuery({ queryKey: ['customers'], queryFn: api.customers });
  const [editing, setEditing] = useState<CustomerDto | null>(null);
  const [dialogOpen, setDialogOpen] = useState(false);
  const [creditFor, setCreditFor] = useState<CustomerDto | null>(null);
  const [giftsFor, setGiftsFor] = useState<CustomerDto | null>(null);
  const [rewardsFor, setRewardsFor] = useState<CustomerDto | null>(null);
  const [buyListFor, setBuyListFor] = useState<number | null>(null);
  const [pinFor, setPinFor] = useState<CustomerDto | null>(null);
  const program = useRewardStatus();
  // Points and levels stay in sight while someone has them, even after the program is turned off.
  const showRewards = program.enabled || (data ?? []).some((c) => c.rewardLevel || c.points);
  const { canAny } = usePermissions();
  const { isPersonal } = useEdition();
  const canSeeGifts = !isPersonal && canAny('inventory.writeoff', 'inventory.view', 'reports.read');
  const canSeeBuyLists = canAny('sales.holds.view');
  const canSetPins = !isPersonal && canAny('sales.customers.edit');

  const del = useMutation({
    mutationFn: (id: number) => api.customerDelete(id),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['customers'] }),
  });

  if (isLoading || !data) return <CircularProgress />;
  // The eBay column only once the eBay sync made a customer of a buyer.
  const showEbay = data.some((c) => !!c.ebayUsername);
  const showCardNexus = !isPersonal && data.some((c) => !!c.cardNexusUsername);
  return (
    <Stack spacing={1} alignItems="flex-start">
      <Button
        startIcon={<AddIcon />}
        variant="outlined"
        onClick={() => {
          setEditing(null);
          setDialogOpen(true);
        }}
      >
        {t('sales.customers.newCustomer')}
      </Button>
      {del.isError && (
        <Alert severity="error" onClose={() => del.reset()} sx={{ alignSelf: 'stretch' }}>
          {(del.error as Error).message}
        </Alert>
      )}
      <Paper variant="outlined" sx={{ alignSelf: 'stretch' }}>
        <Table size="small">
          <TableHead>
            <TableRow>
              <TableCell>{t('common.labels.name')}</TableCell>
              <TableCell>{t('common.labels.email')}</TableCell>
              <TableCell>{t('common.labels.phone')}</TableCell>
              <TableCell>{t('common.labels.location')}</TableCell>
              {!isPersonal && <TableCell align="right">{t('sales.customers.storeCredit')}</TableCell>}
              {showRewards && <TableCell>{t('rewards.customer.columnLevel')}</TableCell>}
              {showRewards && <TableCell align="right">{t('rewards.customer.columnPoints')}</TableCell>}
              {showEbay && <TableCell>{t('sales.customers.ebay')}</TableCell>}
              {showCardNexus && <TableCell>{t('common.channels.CardNexus')}</TableCell>}
              <TableCell align="right"></TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            {data.map((c) => (
              <TableRow key={c.id} hover>
                <TableCell>
                  {c.name}
                  {c.taxExempt && (
                    <Chip size="small" variant="outlined" label={t('sales.customers.taxExempt')} sx={{ ml: 1 }} />
                  )}
                </TableCell>
                <TableCell>{c.email}</TableCell>
                <TableCell>{c.phone}</TableCell>
                <TableCell>{[c.city, c.state].filter(Boolean).join(', ')}</TableCell>
                {!isPersonal && (
                  <TableCell align="right">
                    <Link component="button" variant="body2" onClick={() => setCreditFor(c)}>
                      {fmt.money(c.storeCredit ?? 0)}
                    </Link>
                  </TableCell>
                )}
                {showRewards && <TableCell>{c.rewardLevel && <RewardLevelBadge level={c.rewardLevel} />}</TableCell>}
                {showRewards && (
                  <TableCell align="right">
                    <Link component="button" variant="body2" onClick={() => setRewardsFor(c)}>
                      {fmt.number(c.points ?? 0)}
                    </Link>
                  </TableCell>
                )}
                {showEbay && (
                  <TableCell>
                    {c.ebayUsername && (
                      <>
                        <Typography variant="body2">{c.ebayUsername}</Typography>
                        <Typography variant="caption" color="text.secondary">
                          {t('sales.customers.ebaySpend', { count: c.ebayOrders ?? 0, spend: fmt.money(c.ebaySpend ?? 0) })}
                        </Typography>
                      </>
                    )}
                  </TableCell>
                )}
                {showCardNexus && (
                  <TableCell>
                    {c.cardNexusUsername && (
                      <>
                        <Typography variant="body2">{c.cardNexusUsername}</Typography>
                        <Typography variant="caption" color="text.secondary">
                          {t('sales.customers.ebaySpend', { count: c.cardNexusOrders ?? 0, spend: fmt.money(c.cardNexusSpend ?? 0) })}
                        </Typography>
                      </>
                    )}
                  </TableCell>
                )}
                <TableCell align="right">
                  {showRewards && (
                    <Tooltip title={t('rewards.button')}>
                      <IconButton size="small" aria-label={t('rewards.button')} onClick={() => setRewardsFor(c)}>
                        <WorkspacePremiumIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                  )}
                  {canSeeBuyLists && (
                    <Tooltip
                      title={
                        c.holdsActive
                          ? t('sales.customerBuyLists.buttonHolds', { wanted: c.buyListOpen ?? 0, held: c.holdsActive })
                          : t('sales.customerBuyLists.button', { count: c.buyListOpen ?? 0 })
                      }
                    >
                      <IconButton size="small" aria-label={t('sales.customerBuyLists.buttonLabel')} onClick={() => setBuyListFor(c.id)}>
                        <Badge
                          color={c.holdsActive ? 'secondary' : 'default'}
                          badgeContent={c.holdsActive || c.buyListOpen || 0}
                          max={99}
                          sx={{ '& .MuiBadge-badge': { fontSize: 10, height: 16, minWidth: 16 } }}
                        >
                          <BookmarkAddedIcon fontSize="small" />
                        </Badge>
                      </IconButton>
                    </Tooltip>
                  )}
                  {canSetPins && (
                    <Tooltip title={t(c.kioskPinSet ? 'sales.kioskPin.buttonSet' : 'sales.kioskPin.buttonNotSet')}>
                      <IconButton
                        size="small"
                        color={c.kioskPinSet ? 'primary' : 'default'}
                        aria-label={t(c.kioskPinSet ? 'sales.kioskPin.buttonSet' : 'sales.kioskPin.buttonNotSet')}
                        onClick={() => setPinFor(c)}
                      >
                        <PinIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                  )}
                  {canSeeGifts && (
                    <Tooltip title={t('inventory.gifts.button')}>
                      <IconButton size="small" aria-label={t('inventory.gifts.button')} onClick={() => setGiftsFor(c)}>
                        <RedeemIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                  )}
                  <IconButton
                    size="small"
                    onClick={() => {
                      setEditing(c);
                      setDialogOpen(true);
                    }}
                  >
                    <EditIcon fontSize="small" />
                  </IconButton>
                  <IconButton
                    size="small"
                    onClick={() => {
                      if (confirm(t('sales.customers.deleteConfirm', { name: c.name }))) del.mutate(c.id);
                    }}
                  >
                    <DeleteIcon fontSize="small" />
                  </IconButton>
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </Paper>
      <CustomerDialog open={dialogOpen} initial={editing} onClose={() => setDialogOpen(false)} />
      <StoreCreditDialog customer={creditFor} onClose={() => setCreditFor(null)} />
      <CustomerRewardsDialog customer={rewardsFor} onClose={() => setRewardsFor(null)} />
      <KioskPinDialog customer={pinFor} onClose={() => setPinFor(null)} />
      <CustomerGiftsDialog customer={giftsFor} onClose={() => setGiftsFor(null)} />
      <CustomerBuyListDialog customerId={buyListFor} onClose={() => setBuyListFor(null)} />
    </Stack>
  );
}

/** Sales: one sidebar item per section (`/sales/orders`, `/sales/listings`, …); the old `?tab=` links redirect. */
export function SalesPage() {
  const { section, redirect } = useSectionRoute('/sales', SALES_SECTIONS);
  if (redirect) return redirect;
  if (!section) return null;
  return (
    <Stack spacing={2}>
      <SectionHeading pageKey="sales.title" section={section} />
      {section.key === 'orders' && <OrdersBoard />}
      {section.key === 'listings' && <ListingsTab />}
      {section.key === 'cardnexus' && <CardNexusSection />}
      {section.key === 'cardnexus-offers' && <CardNexusOffersSection />}
      {section.key === 'cardnexus-financials' && <CardNexusFinancialsSection />}
      {section.key === 'customers' && <CustomersTable />}
      {section.key === 'kiosk' && <KioskQueue />}
      {section.key === 'holds' && <HoldsQueue />}
      {section.key === 'customer-buy-lists' && <CustomerBuyListsSection />}
      {section.key === 'ebay' && <EbayPayoutsSection />}
    </Stack>
  );
}
