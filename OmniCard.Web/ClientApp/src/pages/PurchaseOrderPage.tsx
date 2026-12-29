import { Suspense, lazy, useEffect, useState } from 'react';
import { Link as RouterLink, useNavigate, useParams } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Autocomplete,
  Box,
  Button,
  Card,
  CardContent,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  Divider,
  Grid2 as Grid,
  IconButton,
  InputAdornment,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import ArrowBackIcon from '@mui/icons-material/ArrowBack';
import AddIcon from '@mui/icons-material/Add';
import EditIcon from '@mui/icons-material/Edit';
import DeleteIcon from '@mui/icons-material/Delete';
import MoveToInboxIcon from '@mui/icons-material/MoveToInbox';
import QrCodeScannerIcon from '@mui/icons-material/QrCodeScanner';
import { api, ApiError } from '../api/client';
import type {
  PurchasableProductDto,
  PurchaseOrderDto,
  PurchaseOrderLineDto,
  PurchaseReceiveRequest,
  PurchaseReceiveResultDto,
} from '../api/types';
import { usePermissions } from '../context/usePermissions';
import { useGame } from '../context/GameContext';
import { useFormatters } from '../i18n/format';
import { LocationPickerField } from '../components/LocationPickerField';
import { PurchaseOrderHeaderDialog } from '../components/purchasing/PurchaseOrderHeaderDialog';
import { PurchaseOrderStatusChip, dayOnly } from '../components/purchasing/SupplierDialog';
import { asBarcode } from '../components/inventory/SealedCatalogPicker';
import { ProductDialog } from './InventoryPage';

const BarcodeScanner = lazy(() => import('../components/BarcodeScanner').then((m) => ({ default: m.BarcodeScanner })));

const isFinished = (o: PurchaseOrderDto) => o.status === 'Received' || o.status === 'Cancelled';

/** Receiving, with the "more than ordered" question: a refused over-receipt is asked about, then sent again. */
function useReceive(order: PurchaseOrderDto) {
  const qc = useQueryClient();
  const [over, setOver] = useState<{ body: PurchaseReceiveRequest; message: string } | null>(null);
  const [done, setDone] = useState<PurchaseReceiveResultDto | null>(null);
  const mutation = useMutation({
    mutationFn: (body: PurchaseReceiveRequest) => api.purchaseOrderReceive(order.id, body),
    onSuccess: (res) => {
      qc.setQueryData(['purchase-order', order.id], res.order);
      qc.invalidateQueries({ queryKey: ['purchase-orders'] });
      qc.invalidateQueries({ queryKey: ['purchasing-low-stock'] });
      qc.invalidateQueries({ queryKey: ['inventory-products'] });
      if (res.preOrders?.length) qc.invalidateQueries({ queryKey: ['preorders'] });
      setDone(res);
    },
    onError: (err, body) => {
      const code = err instanceof ApiError ? (err.body as { code?: string } | undefined)?.code : undefined;
      if (code === 'overReceipt') setOver({ body, message: err.message });
    },
  });
  const overReceipt = mutation.error instanceof ApiError && (mutation.error.body as { code?: string })?.code === 'overReceipt';
  return {
    receive: (body: PurchaseReceiveRequest) => {
      setDone(null);
      return mutation.mutateAsync(body).catch(() => undefined);
    },
    pending: mutation.isPending,
    // The over-receipt question stands in for its error.
    error: overReceipt ? null : (mutation.error as Error | null),
    done,
    clearDone: () => setDone(null),
    over,
    confirmOver: () => {
      if (!over) return;
      const body = { ...over.body, allowOver: true };
      setOver(null);
      void mutation.mutateAsync(body).catch(() => undefined);
    },
    cancelOver: () => {
      setOver(null);
      mutation.reset();
    },
  };
}

/** One purchase order: its header, lines (add, edit, receive) and deliveries. */
export function PurchaseOrderPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const qc = useQueryClient();
  const { can } = usePermissions();
  const id = Number(useParams().id);
  const query = useQuery({ queryKey: ['purchase-order', id], queryFn: () => api.purchaseOrder(id), enabled: id > 0 });
  const [editing, setEditing] = useState(false);

  const action = useMutation({
    mutationFn: (a: 'ordered' | 'cancel' | 'close' | 'delete') =>
      a === 'delete' ? api.purchaseOrderDelete(id).then(() => null) : api.purchaseOrderAction(id, a),
    onSuccess: (order) => {
      qc.invalidateQueries({ queryKey: ['purchase-orders'] });
      qc.invalidateQueries({ queryKey: ['purchasing-low-stock'] });
      if (order) qc.setQueryData(['purchase-order', id], order);
      else navigate('/purchasing/orders');
    },
  });

  if (query.isLoading) return <CircularProgress />;
  const order = query.data;
  if (!order)
    return (
      <Box>
        <BackLink />
        <Alert severity="warning">{query.error ? (query.error as Error).message : t('purchasing.detail.notFound')}</Alert>
      </Box>
    );

  const manage = can('purchasing.manage') && order.canWrite;
  const receive = can('purchasing.receive') && order.canWrite;
  const finished = isFinished(order);
  const anyReceived = order.lines.some((l) => l.quantityReceived > 0);
  const confirmThen = (message: string, a: 'ordered' | 'cancel' | 'close' | 'delete') => {
    if (confirm(message)) action.mutate(a);
  };

  return (
    <Box>
      <BackLink />
      <Stack direction="row" spacing={1.5} alignItems="center" flexWrap="wrap" useFlexGap sx={{ mb: 2 }}>
        <Typography variant="h4">{t('purchasing.orders.number', { id: order.id })}</Typography>
        <PurchaseOrderStatusChip status={order.status} />
        <Box sx={{ flex: 1 }} />
        {manage && order.status === 'Draft' && (
          <Tooltip title={t('purchasing.detail.markOrderedHint')}>
            <Button variant="contained" onClick={() => action.mutate('ordered')} disabled={action.isPending}>
              {t('purchasing.detail.markOrdered')}
            </Button>
          </Tooltip>
        )}
        {(manage || receive) && order.status === 'PartlyReceived' && (
          <Tooltip title={t('purchasing.detail.closeHint')}>
            <Button
              variant="outlined"
              onClick={() => confirmThen(t('purchasing.detail.confirmClose'), 'close')}
              disabled={action.isPending}
            >
              {t('purchasing.detail.close')}
            </Button>
          </Tooltip>
        )}
        {manage && (order.status === 'Draft' || order.status === 'Ordered') && !anyReceived && (
          <Button
            color="warning"
            onClick={() => confirmThen(t('purchasing.detail.confirmCancel'), 'cancel')}
            disabled={action.isPending}
          >
            {t('purchasing.detail.cancel')}
          </Button>
        )}
        {manage && (order.status === 'Draft' || order.status === 'Cancelled') && !anyReceived && (
          <Button
            color="error"
            startIcon={<DeleteIcon />}
            onClick={() => confirmThen(t('purchasing.detail.confirmDelete'), 'delete')}
            disabled={action.isPending}
          >
            {t('purchasing.detail.delete')}
          </Button>
        )}
      </Stack>
      {action.error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => action.reset()}>
          {(action.error as Error).message}
        </Alert>
      )}
      {!order.canWrite && (
        <Alert severity="info" sx={{ mb: 2 }}>
          {t('purchasing.detail.readOnly')}
        </Alert>
      )}

      <HeaderCard order={order} canEdit={manage && order.status !== 'Cancelled'} onEdit={() => setEditing(true)} />

      {receive && !finished && order.lines.length > 0 && <ScanReceiveCard order={order} />}

      <LinesCard order={order} manage={manage && !finished} receive={receive && !finished} />

      <ReceiptsCard order={order} />

      <PurchaseOrderHeaderDialog
        open={editing}
        initial={order}
        onClose={() => setEditing(false)}
        onSaved={() => undefined}
      />
    </Box>
  );
}

function BackLink() {
  const { t } = useTranslation();
  return (
    <Button component={RouterLink} to="/purchasing/orders" startIcon={<ArrowBackIcon />} size="small" sx={{ mb: 1 }}>
      {t('purchasing.detail.back')}
    </Button>
  );
}

function HeaderCard({ order, canEdit, onEdit }: { order: PurchaseOrderDto; canEdit: boolean; onEdit: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const row = (label: string, value: string) => (
    <Stack direction="row" justifyContent="space-between" spacing={2}>
      <Typography variant="body2" color="text.secondary">
        {label}
      </Typography>
      <Typography variant="body2">{value}</Typography>
    </Stack>
  );
  return (
    <Card variant="outlined" sx={{ mb: 2 }}>
      <CardContent>
        <Grid container spacing={3}>
          <Grid size={{ xs: 12, md: 7 }}>
            <Stack direction="row" alignItems="center" spacing={1}>
              <Typography variant="h6" sx={{ flex: 1 }}>
                {order.supplierName}
              </Typography>
              {canEdit && (
                <Button size="small" startIcon={<EditIcon />} onClick={onEdit}>
                  {t('purchasing.detail.edit')}
                </Button>
              )}
            </Stack>
            <Typography variant="body2" color="text.secondary">
              {[order.siteName, order.reference].filter(Boolean).join(' · ')}
            </Typography>
            <Typography variant="body2" sx={{ mt: 1 }}>
              {t('purchasing.detail.createdBy', { date: fmt.date(order.createdAt), name: order.createdByName || '—' })}
            </Typography>
            {order.orderedAt && (
              <Typography variant="body2">{t('purchasing.detail.orderedOn', { date: fmt.date(order.orderedAt) })}</Typography>
            )}
            {order.expectedAt && !order.receivedAt && (
              <Typography variant="body2">
                {t('purchasing.detail.expectedOn', { date: fmt.date(dayOnly(order.expectedAt)) })}
              </Typography>
            )}
            {order.receivedAt && (
              <Typography variant="body2">{t('purchasing.detail.receivedOn', { date: fmt.date(order.receivedAt) })}</Typography>
            )}
            <Typography variant="body2" sx={{ mt: 1 }}>
              {t('purchasing.detail.receivingLocation')}:{' '}
              {order.receivingLocationName ?? (
                <Typography component="span" variant="body2" color="text.secondary">
                  {t('purchasing.detail.noReceivingLocation')}
                </Typography>
              )}
            </Typography>
            {order.notes && (
              <Typography variant="body2" color="text.secondary" sx={{ mt: 1, whiteSpace: 'pre-wrap' }}>
                {order.notes}
              </Typography>
            )}
          </Grid>
          <Grid size={{ xs: 12, md: 5 }}>
            <Stack spacing={0.5}>
              {row(t('purchasing.detail.subtotal'), fmt.money(order.subtotal))}
              {row(t('purchasing.detail.shipping'), fmt.money(order.shipping))}
              {row(t('purchasing.detail.fees'), fmt.money(order.fees))}
              <Divider />
              <Stack direction="row" justifyContent="space-between">
                <Typography fontWeight={600}>{t('purchasing.detail.total')}</Typography>
                <Typography fontWeight={600}>{fmt.money(order.total)}</Typography>
              </Stack>
            </Stack>
          </Grid>
        </Grid>
      </CardContent>
    </Card>
  );
}

/** Receive by barcode: a USB scanner types the code and presses Enter, or the camera reads it. */
function ScanReceiveCard({ order }: { order: PurchaseOrderDto }) {
  const { t } = useTranslation();
  const [code, setCode] = useState('');
  const [quantity, setQuantity] = useState(1);
  const [locationId, setLocationId] = useState<number | null>(order.receivingLocationId ?? null);
  const [camera, setCamera] = useState(false);
  const r = useReceive(order);
  useEffect(() => setLocationId(order.receivingLocationId ?? null), [order.receivingLocationId]);

  const submit = (text: string) => {
    const upc = asBarcode(text) ?? text.trim();
    if (!upc) return;
    void r.receive({ upc, quantity, locationId, allowOver: false }).then((res) => {
      if (res) setCode('');
    });
  };

  return (
    <Card variant="outlined" sx={{ mb: 2 }}>
      <CardContent>
        <Typography variant="h6" gutterBottom>
          {t('purchasing.receive.title')}
        </Typography>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} alignItems={{ sm: 'flex-start' }}>
          <TextField
            label={t('purchasing.receive.scan')}
            value={code}
            onChange={(e) => setCode(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === 'Enter') {
                e.preventDefault();
                submit(code);
              }
            }}
            helperText={t('purchasing.receive.scanHint')}
            disabled={r.pending}
            autoFocus
            sx={{ flex: 1 }}
            slotProps={{
              input: {
                endAdornment: (
                  <InputAdornment position="end">
                    <Tooltip title={t('inventory.catalogPicker.scanBarcode')}>
                      <IconButton
                        size="small"
                        edge="end"
                        aria-label={t('inventory.catalogPicker.scanBarcode')}
                        color={camera ? 'primary' : 'default'}
                        onClick={() => setCamera((c) => !c)}
                      >
                        <QrCodeScannerIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                  </InputAdornment>
                ),
              },
            }}
          />
          <TextField
            label={t('purchasing.receive.quantity')}
            type="number"
            value={quantity}
            onChange={(e) => setQuantity(Math.max(1, Math.floor(Number(e.target.value) || 1)))}
            slotProps={{ htmlInput: { min: 1 } }}
            sx={{ width: 100 }}
          />
          <LocationPickerField
            label={t('purchasing.receive.location')}
            value={locationId}
            onChange={setLocationId}
            emptyText={t('purchasing.header.none')}
            siteIds={[order.siteId]}
            sx={{ minWidth: 220 }}
          />
        </Stack>
        {camera && (
          <Box sx={{ mt: 2 }}>
            <Suspense fallback={<CircularProgress size={24} />}>
              <BarcodeScanner
                retail
                height={220}
                paused={r.pending || !!r.over}
                onCode={(c) => {
                  const digits = asBarcode(c);
                  if (digits) submit(digits);
                }}
              />
            </Suspense>
          </Box>
        )}
        <ReceiveFeedback r={r} />
      </CardContent>
    </Card>
  );
}

/** What the last receipt did, its error, and the "more than ordered" question. */
function ReceiveFeedback({ r }: { r: ReturnType<typeof useReceive> }) {
  const { t } = useTranslation();
  return (
    <>
      {r.error && (
        <Alert severity="error" sx={{ mt: 2 }}>
          {r.error.message}
        </Alert>
      )}
      {r.done && (
        <Alert severity="success" sx={{ mt: 2 }} onClose={r.clearDone}>
          {t('purchasing.receive.done', {
            count: r.done.receipt.quantity,
            name: r.done.receipt.name,
            location: r.done.receipt.locationName ?? '—',
          })}
        </Alert>
      )}
      {!!r.done?.preOrders?.length && (
        <Alert severity="info" sx={{ mt: 1 }}>
          {t('preorders.receive.setAside', {
            list: r.done.preOrders
              .map((a) => t('preorders.receive.entry', { customer: a.customerName, count: a.quantity, id: a.orderId }))
              .join(', '),
          })}
        </Alert>
      )}
      <Dialog open={!!r.over} onClose={r.cancelOver}>
        <DialogTitle>{t('purchasing.receive.overTitle')}</DialogTitle>
        <DialogContent>
          <DialogContentText>{t('purchasing.receive.overConfirm', { message: r.over?.message ?? '' })}</DialogContentText>
        </DialogContent>
        <DialogActions>
          <Button onClick={r.cancelOver}>{t('common.actions.cancel')}</Button>
          <Button variant="contained" onClick={r.confirmOver}>
            {t('purchasing.receive.receiveAnyway')}
          </Button>
        </DialogActions>
      </Dialog>
    </>
  );
}

function LinesCard({ order, manage, receive }: { order: PurchaseOrderDto; manage: boolean; receive: boolean }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const [editLine, setEditLine] = useState<PurchaseOrderLineDto | null>(null);
  const [receiveLine, setReceiveLine] = useState<PurchaseOrderLineDto | null>(null);
  const remove = useMutation({
    mutationFn: (lineId: number) => api.purchaseOrderRemoveLine(order.id, lineId),
    onSuccess: (o) => {
      qc.setQueryData(['purchase-order', order.id], o);
      qc.invalidateQueries({ queryKey: ['purchase-orders'] });
    },
  });

  return (
    <Card variant="outlined" sx={{ mb: 2 }}>
      <CardContent>
        <Typography variant="h6" gutterBottom>
          {t('purchasing.lines.title')}
        </Typography>
        {manage && <AddLineBar order={order} />}
        {remove.error && (
          <Alert severity="error" sx={{ mb: 1 }} onClose={() => remove.reset()}>
            {(remove.error as Error).message}
          </Alert>
        )}
        {order.lines.length === 0 ? (
          <Typography color="text.secondary">{t('purchasing.lines.empty')}</Typography>
        ) : (
          <Box sx={{ overflowX: 'auto' }}>
            <Table size="small">
              <TableHead>
                <TableRow>
                  <TableCell>{t('purchasing.lines.columns.product')}</TableCell>
                  <TableCell align="right">{t('purchasing.lines.columns.ordered')}</TableCell>
                  <TableCell align="right">{t('purchasing.lines.columns.received')}</TableCell>
                  <TableCell align="right">{t('purchasing.lines.columns.unitCost')}</TableCell>
                  <TableCell align="right">
                    <Tooltip title={t('purchasing.lines.landedHint')}>
                      <span>{t('purchasing.lines.columns.landed')}</span>
                    </Tooltip>
                  </TableCell>
                  <TableCell align="right">{t('purchasing.lines.columns.lineTotal')}</TableCell>
                  {(manage || receive) && <TableCell />}
                </TableRow>
              </TableHead>
              <TableBody>
                {order.lines.map((l) => (
                  <TableRow key={l.id} hover>
                    <TableCell>
                      <Stack direction="row" spacing={1.5} alignItems="center">
                        {l.imageUri ? (
                          <Box
                            component="img"
                            src={l.imageUri}
                            alt=""
                            sx={{ width: 36, height: 36, objectFit: 'contain', borderRadius: 0.5, flexShrink: 0 }}
                          />
                        ) : (
                          <Box sx={{ width: 36, flexShrink: 0 }} />
                        )}
                        <Box sx={{ minWidth: 0 }}>
                          <Typography variant="body2" fontWeight={500}>
                            {l.name}
                          </Typography>
                          <Typography variant="caption" color={l.productExists ? 'text.secondary' : 'error'}>
                            {l.productExists
                              ? [l.setCode, l.upc].filter(Boolean).join(' · ')
                              : t('purchasing.lines.deleted')}
                          </Typography>
                        </Box>
                      </Stack>
                    </TableCell>
                    <TableCell align="right">{fmt.number(l.quantityOrdered)}</TableCell>
                    <TableCell align="right">
                      <Typography
                        variant="body2"
                        color={
                          l.quantityReceived >= l.quantityOrdered
                            ? 'success.main'
                            : l.quantityReceived > 0
                              ? 'warning.main'
                              : undefined
                        }
                      >
                        {fmt.number(l.quantityReceived)}
                      </Typography>
                    </TableCell>
                    <TableCell align="right">{fmt.money(l.unitCost)}</TableCell>
                    <TableCell align="right">{fmt.money(l.landedUnitCost)}</TableCell>
                    <TableCell align="right">{fmt.money(l.unitCost * l.quantityOrdered)}</TableCell>
                    {(manage || receive) && (
                      <TableCell align="right" sx={{ whiteSpace: 'nowrap' }}>
                        {receive && l.productExists && (
                          <Tooltip title={t('purchasing.lines.receive')}>
                            <IconButton
                              size="small"
                              color="primary"
                              aria-label={t('purchasing.lines.receive')}
                              onClick={() => setReceiveLine(l)}
                            >
                              <MoveToInboxIcon fontSize="small" />
                            </IconButton>
                          </Tooltip>
                        )}
                        {manage && (
                          <Tooltip title={t('purchasing.lines.edit')}>
                            <IconButton size="small" aria-label={t('purchasing.lines.edit')} onClick={() => setEditLine(l)}>
                              <EditIcon fontSize="small" />
                            </IconButton>
                          </Tooltip>
                        )}
                        {manage && l.quantityReceived === 0 && (
                          <Tooltip title={t('purchasing.lines.remove')}>
                            <IconButton
                              size="small"
                              aria-label={t('purchasing.lines.remove')}
                              onClick={() => {
                                if (confirm(t('purchasing.lines.confirmRemove', { name: l.name }))) remove.mutate(l.id);
                              }}
                            >
                              <DeleteIcon fontSize="small" />
                            </IconButton>
                          </Tooltip>
                        )}
                      </TableCell>
                    )}
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </Box>
        )}
      </CardContent>
      <LineEditDialog order={order} line={editLine} onClose={() => setEditLine(null)} />
      {receiveLine && <ReceiveLineDialog order={order} line={receiveLine} onClose={() => setReceiveLine(null)} />}
    </Card>
  );
}

/** Pick a sealed product (search or a new one) with a quantity and unit cost, and add it to the order. */
function AddLineBar({ order }: { order: PurchaseOrderDto }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { game } = useGame();
  const games = useQuery({ queryKey: ['games'], queryFn: api.games });
  const [text, setText] = useState('');
  const [debounced, setDebounced] = useState('');
  const [product, setProduct] = useState<PurchasableProductDto | null>(null);
  const [quantity, setQuantity] = useState(1);
  const [unitCost, setUnitCost] = useState<number | ''>('');
  const [creating, setCreating] = useState(false);
  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced(text), 250);
    return () => window.clearTimeout(timer);
  }, [text]);
  const options = useQuery({
    queryKey: ['purchasable-products', debounced],
    queryFn: () => api.purchasableProducts(debounced),
  });

  const pick = (p: PurchasableProductDto | null) => {
    setProduct(p);
    if (p?.lastUnitCost != null) setUnitCost(p.lastUnitCost);
  };
  const add = useMutation({
    mutationFn: () => api.purchaseOrderAddLine(order.id, product!.id, quantity, Number(unitCost) || 0),
    onSuccess: (o) => {
      qc.setQueryData(['purchase-order', order.id], o);
      qc.invalidateQueries({ queryKey: ['purchase-orders'] });
      setProduct(null);
      setText('');
      setQuantity(1);
      setUnitCost('');
    },
  });

  return (
    <Box sx={{ mb: 2 }}>
      <Stack direction={{ xs: 'column', md: 'row' }} spacing={1.5} alignItems={{ md: 'flex-start' }}>
        <Autocomplete
          sx={{ flex: 1, minWidth: 260 }}
          options={options.data ?? []}
          value={product}
          onChange={(_, v) => pick(v)}
          inputValue={text}
          onInputChange={(_, v) => setText(v)}
          filterOptions={(x) => x}
          getOptionLabel={(o) => o.name}
          isOptionEqualToValue={(a, b) => a.id === b.id}
          loading={options.isFetching}
          renderOption={(props, o) => (
            <li {...props} key={o.id}>
              <Box>
                <Typography variant="body2">{o.name}</Typography>
                <Typography variant="caption" color="text.secondary">
                  {[
                    o.game,
                    t(`inventory.categories.${o.category}`, { defaultValue: o.category }),
                    o.setCode,
                    o.lastUnitCost != null ? t('purchasing.lines.lastPaid', { price: fmt.money(o.lastUnitCost) }) : null,
                  ]
                    .filter(Boolean)
                    .join(' · ')}
                </Typography>
              </Box>
            </li>
          )}
          renderInput={(params) => (
            <TextField {...params} label={t('purchasing.lines.add')} helperText={t('purchasing.lines.addHint')} size="small" />
          )}
        />
        <TextField
          label={t('purchasing.lines.quantity')}
          type="number"
          size="small"
          value={quantity}
          onChange={(e) => setQuantity(Math.max(1, Math.floor(Number(e.target.value) || 1)))}
          slotProps={{ htmlInput: { min: 1 } }}
          sx={{ width: 90 }}
        />
        <TextField
          label={t('purchasing.lines.unitCost')}
          type="number"
          size="small"
          value={unitCost}
          onChange={(e) => setUnitCost(e.target.value === '' ? '' : Math.max(0, Number(e.target.value)))}
          slotProps={{ htmlInput: { min: 0, step: 0.01 } }}
          sx={{ width: 130 }}
        />
        <Button variant="contained" startIcon={<AddIcon />} disabled={!product || add.isPending} onClick={() => add.mutate()}>
          {t('purchasing.lines.addLine')}
        </Button>
        <Button onClick={() => setCreating(true)}>{t('purchasing.lines.newProduct')}</Button>
      </Stack>
      {add.error && (
        <Alert severity="error" sx={{ mt: 1 }}>
          {(add.error as Error).message}
        </Alert>
      )}
      <ProductDialog
        open={creating}
        initial={null}
        defaultGame={game || games.data?.[0]?.id || ''}
        onClose={() => setCreating(false)}
        onSaved={(p) => {
          qc.invalidateQueries({ queryKey: ['purchasable-products'] });
          pick({ id: p.id, name: p.name, game: p.game ?? '', category: '' });
        }}
      />
    </Box>
  );
}

function LineEditDialog({
  order,
  line,
  onClose,
}: {
  order: PurchaseOrderDto;
  line: PurchaseOrderLineDto | null;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const [quantity, setQuantity] = useState(1);
  const [unitCost, setUnitCost] = useState(0);
  const [shownId, setShownId] = useState<number | null>(null);
  if (line && line.id !== shownId) {
    setShownId(line.id);
    setQuantity(line.quantityOrdered);
    setUnitCost(line.unitCost);
  }
  if (!line && shownId !== null) setShownId(null);
  const save = useMutation({
    mutationFn: () => api.purchaseOrderUpdateLine(order.id, line!.id, quantity, unitCost),
    onSuccess: (o) => {
      qc.setQueryData(['purchase-order', order.id], o);
      qc.invalidateQueries({ queryKey: ['purchase-orders'] });
      onClose();
    },
  });
  return (
    <Dialog open={!!line} onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>{t('purchasing.lines.edit')}</DialogTitle>
      <DialogContent>
        <Typography variant="body2" sx={{ mb: 2 }}>
          {line?.name}
        </Typography>
        <Stack direction="row" spacing={2}>
          <TextField
            label={t('purchasing.lines.quantity')}
            type="number"
            value={quantity}
            onChange={(e) => setQuantity(Math.max(1, Math.floor(Number(e.target.value) || 1)))}
            slotProps={{ htmlInput: { min: Math.max(1, line?.quantityReceived ?? 1) } }}
            fullWidth
          />
          <TextField
            label={t('purchasing.lines.unitCost')}
            type="number"
            value={unitCost}
            onChange={(e) => setUnitCost(Math.max(0, Number(e.target.value) || 0))}
            slotProps={{ htmlInput: { min: 0, step: 0.01 } }}
            fullWidth
          />
        </Stack>
        {save.error && (
          <Alert severity="error" sx={{ mt: 2 }}>
            {(save.error as Error).message}
          </Alert>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button variant="contained" disabled={save.isPending} onClick={() => save.mutate()}>
          {t('common.actions.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

function ReceiveLineDialog({
  order,
  line,
  onClose,
}: {
  order: PurchaseOrderDto;
  line: PurchaseOrderLineDto;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const left = Math.max(0, line.quantityOrdered - line.quantityReceived);
  const [quantity, setQuantity] = useState(Math.max(1, left));
  const [locationId, setLocationId] = useState<number | null>(order.receivingLocationId ?? null);
  const r = useReceive(order);
  // Close once it's in (also after "Receive anyway").
  useEffect(() => {
    if (r.done) onClose();
  }, [r.done, onClose]);

  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>{t('purchasing.receive.dialogTitle', { name: line.name })}</DialogTitle>
      <DialogContent>
        <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
          {left > 0 ? t('purchasing.receive.remaining', { count: left }) : t('purchasing.receive.allArrived')}
        </Typography>
        <Stack spacing={2}>
          <TextField
            label={t('purchasing.receive.quantity')}
            type="number"
            value={quantity}
            onChange={(e) => setQuantity(Math.max(1, Math.floor(Number(e.target.value) || 1)))}
            slotProps={{ htmlInput: { min: 1 } }}
            autoFocus
          />
          <LocationPickerField
            label={t('purchasing.receive.location')}
            value={locationId}
            onChange={setLocationId}
            emptyText={t('purchasing.header.none')}
            siteIds={[order.siteId]}
            departments={line.department ? [line.department] : undefined}
          />
          <Typography variant="caption" color="text.secondary">
            {t('purchasing.receive.costHint', { cost: fmt.money(line.landedUnitCost) })}
          </Typography>
        </Stack>
        <ReceiveFeedback r={{ ...r, done: null }} />
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
        <Button
          variant="contained"
          disabled={r.pending}
          onClick={() =>
            void r.receive({ lineId: line.id, quantity, locationId, allowOver: false })
          }
        >
          {t('purchasing.receive.submit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

function ReceiptsCard({ order }: { order: PurchaseOrderDto }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  return (
    <Card variant="outlined">
      <CardContent>
        <Typography variant="h6" gutterBottom>
          {t('purchasing.receipts.title')}
        </Typography>
        {order.receipts.length === 0 ? (
          <Typography color="text.secondary">{t('purchasing.receipts.empty')}</Typography>
        ) : (
          <Box sx={{ overflowX: 'auto' }}>
            <Table size="small">
              <TableHead>
                <TableRow>
                  <TableCell>{t('purchasing.receipts.columns.when')}</TableCell>
                  <TableCell>{t('purchasing.receipts.columns.product')}</TableCell>
                  <TableCell align="right">{t('purchasing.receipts.columns.quantity')}</TableCell>
                  <TableCell align="right">{t('purchasing.receipts.columns.cost')}</TableCell>
                  <TableCell>{t('purchasing.receipts.columns.location')}</TableCell>
                  <TableCell>{t('purchasing.receipts.columns.by')}</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {[...order.receipts].reverse().map((r) => (
                  <TableRow key={r.id}>
                    <TableCell>{fmt.dateTime(r.receivedAt)}</TableCell>
                    <TableCell>{r.name}</TableCell>
                    <TableCell align="right">{fmt.number(r.quantity)}</TableCell>
                    <TableCell align="right">{fmt.money(r.landedUnitCost)}</TableCell>
                    <TableCell>{r.locationName ?? '—'}</TableCell>
                    <TableCell>{r.receivedByName}</TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </Box>
        )}
      </CardContent>
    </Card>
  );
}
