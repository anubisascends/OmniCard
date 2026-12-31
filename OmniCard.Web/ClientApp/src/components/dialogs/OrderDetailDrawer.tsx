import { lazy, Suspense, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  Drawer,
  FormControlLabel,
  IconButton,
  InputAdornment,
  MenuItem,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Tooltip,
  Typography,
} from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import DeleteIcon from '@mui/icons-material/Delete';
import ReceiptLongIcon from '@mui/icons-material/ReceiptLong';
import QrCodeScannerIcon from '@mui/icons-material/QrCodeScanner';
import { api } from '../../api/client';
import type { OrderDetailDto, SellableListingDto } from '../../api/types';
import { useSite } from '../../context/SiteContext';
import { useEdition } from '../../context/useEdition';
import { usePermissions } from '../../context/usePermissions';
import { PaymentHistory } from '../counter/PaymentHistory';
import { OrderPaymentsSection } from './OrderPaymentsSection';
import { OrderReturnsSection, ReturnButton } from './OrderReturns';
import { EbayOrderSection } from '../ebay/EbayOrderSection';
import { CardNexusOrderSection } from '../cardnexus/CardNexusOrderSection';
import { useGame } from '../../context/GameContext';
import { useFormatters } from '../../i18n/format';

import { SelectField } from '../SelectField';
const CHANNELS = ['Manual', 'TcgPlayer', 'Ebay'];

// The barcode decoder is sizeable — only fetched when a label scan is opened.
const BarcodeScanner = lazy(() => import('../BarcodeScanner').then((m) => ({ default: m.BarcodeScanner })));

interface HeaderForm {
  channel: string;
  orderNumber: string;
  trackingNumber: string;
  carrier: string;
  shippingChargedToBuyer: number;
  shippingCost: number;
  marketplaceFees: number;
  notes: string;
  /** The site the order is sold and fulfilled at. */
  siteId: number;
}

/** Add-line search: find a copy to sell (singles and sealed product), set a quantity and a sale price
 *  (defaults to the listed price, else a sealed product's shelf price, else market) and add it to the order.
 *  "Listed only" (the default) offers copies listed for sale; "In stock" offers every copy, listed ones marked.
 *  The box also takes a UPC or a scanned card label. Copies at the order's site come first; copies at other
 *  sites are marked with their site, or left out with "Only this site". */
function AddLineSearch({ orderId, siteId, onAdded }: { orderId: number; siteId?: number; onAdded: () => void }) {
  const { t } = useTranslation();
  const { game } = useGame();
  const { multiSite } = useSite();
  const qc = useQueryClient();
  const [q, setQ] = useState('');
  const [onlySite, setOnlySite] = useState(false);
  const [inStock, setInStock] = useState(false);
  const [debounced, setDebounced] = useState('');
  useEffect(() => {
    const h = setTimeout(() => setDebounced(q.trim()), 250);
    return () => clearTimeout(h);
  }, [q]);
  const search = useQuery({
    queryKey: ['order-sellable', game, debounced, siteId, onlySite && multiSite, inStock],
    queryFn: () =>
      api.orderSellable({
        game,
        q: debounced,
        take: 20,
        siteId,
        onlySite: (onlySite && multiSite) || undefined,
        inStock: inStock || undefined,
      }),
    enabled: debounced.length >= 2,
  });
  const add = useMutation({
    mutationFn: ({ lotId, price, quantity }: { lotId: number; price: number; quantity: number }) =>
      api.orderAddLine(orderId, lotId, price, quantity),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['order-sellable'] });
      onAdded();
    },
  });

  return (
    <Box>
      <Stack direction="row" spacing={1} alignItems="center">
        <TextField
          size="small"
          fullWidth
          label={inStock ? t('sales.orderDetail.addInStock') : t('sales.orderDetail.addCard')}
          value={q}
          onChange={(e) => setQ(e.target.value)}
        />
        <ToggleButtonGroup
          size="small"
          exclusive
          value={inStock ? 'stock' : 'listed'}
          onChange={(_, v) => v && setInStock(v === 'stock')}
        >
          <ToggleButton value="listed" sx={{ whiteSpace: 'nowrap' }}>
            {t('sales.orderDetail.listedOnly')}
          </ToggleButton>
          <ToggleButton value="stock" sx={{ whiteSpace: 'nowrap' }}>
            {t('sales.orderDetail.inStock')}
          </ToggleButton>
        </ToggleButtonGroup>
      </Stack>
      {multiSite && siteId != null && (
        <FormControlLabel
          control={<Checkbox size="small" checked={onlySite} onChange={(e) => setOnlySite(e.target.checked)} />}
          label={t('sales.orderDetail.onlyThisSite')}
        />
      )}
      {add.error && (
        <Alert severity="error" sx={{ mt: 1 }}>
          {(add.error as Error).message}
        </Alert>
      )}
      {search.data && search.data.length === 0 && (
        <Typography variant="body2" color="text.secondary" sx={{ mt: 1 }}>
          {inStock
            ? t('sales.orderDetail.noStockMatches', { q: debounced })
            : t('sales.orderDetail.noListedMatches', { q: debounced })}
        </Typography>
      )}
      {search.data && search.data.length > 0 && (
        <Stack spacing={0.5} sx={{ mt: 1, maxHeight: 260, overflowY: 'auto' }}>
          {search.data.map((c) => (
            <AddLineRow
              key={c.lotId}
              card={c}
              showListing={inStock}
              onAdd={(price, quantity) => add.mutate({ lotId: c.lotId, price, quantity })}
            />
          ))}
        </Stack>
      )}
    </Box>
  );
}

function AddLineRow({
  card,
  showListing,
  onAdd,
}: {
  card: SellableListingDto;
  showListing: boolean;
  onAdd: (price: number, quantity: number) => void;
}) {
  const { t } = useTranslation();
  const [price, setPrice] = useState(card.price ?? card.listedPrice ?? 0);
  const [quantity, setQuantity] = useState(1);
  const sealed = card.category != null && card.category !== 'Single';
  const details = [
    card.setCode?.toUpperCase(),
    card.collectorNumber && `#${card.collectorNumber}`,
    card.condition,
    card.isFoil && t('common.labels.foil'),
    card.available > 1 && t('sales.orderDetail.availableCopies', { n: card.available }),
    card.siteName && t('sales.orderDetail.atSite', { site: card.siteName }),
  ].filter(Boolean);
  const qty = Math.min(Math.max(1, quantity), card.available);
  return (
    <Stack direction="row" spacing={1} alignItems="center">
      <Typography variant="body2" sx={{ flexGrow: 1, minWidth: 0 }} noWrap>
        {[card.name, ...details].join(' · ')}
      </Typography>
      {sealed && <Chip size="small" variant="outlined" label={t(`inventory.categories.${card.category}`)} />}
      {showListing && card.isListed && (
        <Tooltip title={t('sales.orderDetail.listedHint')}>
          <Chip
            size="small"
            color="info"
            label={card.channel ? t(`common.channels.${card.channel}`) : t('sales.orderDetail.listed')}
          />
        </Tooltip>
      )}
      {card.available > 1 && (
        <TextField
          size="small"
          type="number"
          label={t('sales.listings.qty')}
          value={quantity}
          onChange={(e) => setQuantity(Number(e.target.value))}
          slotProps={{ htmlInput: { min: 1, max: card.available } }}
          sx={{ width: 72 }}
        />
      )}
      <TextField
        size="small"
        type="number"
        value={price}
        onChange={(e) => setPrice(Number(e.target.value))}
        sx={{ width: 90 }}
      />
      <IconButton size="small" color="primary" onClick={() => onAdd(price, qty)}>
        <AddIcon fontSize="small" />
      </IconButton>
    </Stack>
  );
}

/** Camera dialog that reads a shipping-label barcode and hands back the scan. */
function ScanLabelDialog({ open, onClose, onCode }: { open: boolean; onClose: () => void; onCode: (code: string) => void }) {
  const { t } = useTranslation();
  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>{t('sales.orderDetail.scanLabelTitle')}</DialogTitle>
      <DialogContent>
        {open && (
          <Suspense fallback={<CircularProgress />}>
            <BarcodeScanner onCode={onCode} height={280} />
          </Suspense>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('common.actions.cancel')}</Button>
      </DialogActions>
    </Dialog>
  );
}

/** A completed counter sale: who rang it up, its totals as the receipt prints them, and how it was paid. */
function CounterSaleSummary({ detail }: { detail: OrderDetailDto }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const o = detail.order;
  const items = detail.lines.reduce((sum, l) => sum + l.unitSalePrice * l.quantity, 0);
  const discount = o.discountTotal ?? 0;
  const tax = o.taxTotal ?? 0;
  const total = items - discount + (o.pricesIncludeTax ? 0 : tax) + o.shippingChargedToBuyer;
  // What went back on a return shows there.
  const payments = (detail.payments ?? []).filter((p) => p.returnId == null);
  // A ticket thrown away with payments on it: it was never a sale.
  const voidedTicket = o.status === 'Cancelled' && !(detail.returns?.length);
  const row = (label: string, value: string, bold = false) => (
    <Stack direction="row" justifyContent="space-between">
      <Typography variant="body2" fontWeight={bold ? 600 : undefined}>{label}</Typography>
      <Typography variant="body2" fontWeight={bold ? 600 : undefined}>{value}</Typography>
    </Stack>
  );
  return (
    <Stack spacing={0.5}>
      <Typography variant="body2" color="text.secondary">
        {t(voidedTicket ? 'sales.orderDetail.counterVoided' : 'sales.orderDetail.counterSale', {
          when: o.completedAt ? fmt.dateTime(o.completedAt) : fmt.date(o.orderDate),
          cashier: o.cashierName || t('sales.orderDetail.unknownCashier'),
        })}
      </Typography>
      {row(t('sales.orderDetail.itemsTotal'), fmt.money(items))}
      {discount > 0 && row(t('sales.orderDetail.discount'), fmt.money(-discount))}
      {tax > 0 && !o.pricesIncludeTax && row(o.taxLabel || t('sales.orderDetail.tax'), fmt.money(tax))}
      {row(t('sales.orderDetail.total'), fmt.money(total), true)}
      {tax > 0 && o.pricesIncludeTax &&
        row(t('sales.orderDetail.includedTax', { label: o.taxLabel || t('sales.orderDetail.tax') }), fmt.money(tax))}
      {payments.length > 0 && (
        <Box sx={{ pt: 1 }}>
          <Typography variant="subtitle1" gutterBottom>
            {t('sales.orderDetail.payments.title')}
          </Typography>
          <PaymentHistory payments={payments} />
        </Box>
      )}
    </Stack>
  );
}

export function OrderDetailDrawer({ orderId, onClose }: { orderId: number | null; onClose: () => void }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const qc = useQueryClient();
  const { sites, multiSite } = useSite();
  const { isPersonal } = useEdition();
  const { can } = usePermissions();
  const open = orderId != null;
  const detail = useQuery({
    queryKey: ['order', orderId],
    queryFn: () => api.order(orderId!),
    enabled: open,
  });

  const [form, setForm] = useState<HeaderForm | null>(null);
  const [scanOpen, setScanOpen] = useState(false);
  const [trackingWarning, setTrackingWarning] = useState<string | null>(null);
  useEffect(() => {
    if (detail.data) {
      const o = detail.data.order;
      setTrackingWarning(null);
      setForm({
        channel: o.channel,
        orderNumber: o.orderNumber ?? '',
        trackingNumber: o.trackingNumber ?? '',
        carrier: o.carrier ?? '',
        shippingChargedToBuyer: o.shippingChargedToBuyer,
        shippingCost: o.shippingCost,
        marketplaceFees: o.marketplaceFees,
        notes: o.notes ?? '',
        siteId: o.siteId,
      });
    }
  }, [detail.data]);

  const invalidate = () => {
    qc.invalidateQueries({ queryKey: ['order', orderId] });
    qc.invalidateQueries({ queryKey: ['orders'] });
    qc.invalidateQueries({ queryKey: ['dashboard'] });
  };

  // A scanned label barcode carries carrier routing data around the tracking number — let the server
  // extract it (the same rules the Ship page matches with), and flag it if another order already has it.
  const onLabelScanned = async (code: string) => {
    setScanOpen(false);
    try {
      const result = await api.orderShipScan(code, false);
      setForm((f) => (f ? { ...f, trackingNumber: result.tracking } : f));
      const others = result.orders.filter((o) => o.id !== orderId);
      setTrackingWarning(
        others.length > 0
          ? t('sales.orderDetail.trackingInUse', {
              orders: others.map((o) => t('sales.orderDetail.orderTitle', { id: o.id })).join(', '),
            })
          : null,
      );
    } catch (e) {
      setTrackingWarning((e as Error).message);
    }
  };

  const save = useMutation({
    mutationFn: () => {
      const { siteId, ...header } = form!;
      return api.orderUpdate(orderId!, {
        ...header,
        orderNumber: header.orderNumber || null,
        notes: header.notes || null,
        // Only a change of site is sent (moving it needs write access to the new site).
        siteId: siteId !== detail.data?.order.siteId ? siteId : undefined,
      });
    },
    onSuccess: invalidate,
  });
  const removeLine = useMutation({
    mutationFn: (lineId: number) => api.orderRemoveLine(lineId),
    onSuccess: invalidate,
  });
  const del = useMutation({
    mutationFn: () => api.orderDelete(orderId!),
    onSuccess: () => {
      invalidate();
      onClose();
    },
  });

  const status = detail.data?.order.status;
  // A counter sale is finished when it shows up here (open carts live on the Counter page): it has no
  // shipping header to edit, but shows its discounts, tax and payments.
  const isCounter = detail.data?.order.channel === 'Counter';
  // Only the CardNexus sync makes these orders: the channel stays as it is.
  const isCardNexus = detail.data?.order.channel === 'CardNexus';
  const editable = !isCounter && (status === 'Created' || status === 'Packed');

  const set = (k: keyof HeaderForm) => (e: { target: { value: string } }) =>
    setForm((f) => (f ? { ...f, [k]: e.target.value } : f));
  const setNum = (k: keyof HeaderForm) => (e: React.ChangeEvent<HTMLInputElement>) =>
    setForm((f) => (f ? { ...f, [k]: Number(e.target.value) } : f));

  return (
    <Drawer anchor="right" open={open} onClose={onClose}>
      <Box sx={{ width: { xs: '100vw', sm: 460 }, maxWidth: '100vw', p: 2, boxSizing: 'border-box' }}>
        {detail.isLoading || !detail.data || !form ? (
          <CircularProgress />
        ) : (
          <Stack spacing={2}>
            <Stack direction="row" alignItems="center" spacing={1}>
              <Typography variant="h6" sx={{ flexGrow: 1 }}>
                {t('sales.orderDetail.orderTitle', { id: detail.data.order.id })}
              </Typography>
              <Chip size="small" label={status} />
            </Stack>
            <Typography variant="body2" color="text.secondary">
              {detail.data.order.customerName ?? t('sales.orders.customerFallback', { id: detail.data.order.customerId })}
            </Typography>

            {!editable && !isCounter && (
              <Alert severity="info">
                {t('sales.orderDetail.locked', { status: status?.toLowerCase() })}
              </Alert>
            )}

            {isCounter && <CounterSaleSummary detail={detail.data} />}

            {/* Header */}
            {!isCounter && (<>
            <Stack direction="row" spacing={2}>
              <SelectField size="small" label={t('common.labels.channel')} value={form.channel} onChange={set('channel')} disabled={!editable || isCardNexus} sx={{ minWidth: 130 }}>
                {(isCardNexus ? ['CardNexus'] : CHANNELS).map((c) => (
                  <MenuItem key={c} value={c}>{t(`common.channels.${c}`)}</MenuItem>
                ))}
              </SelectField>
              <TextField size="small" label={t('sales.orderDetail.orderNumberShort')} value={form.orderNumber} onChange={set('orderNumber')} disabled={!editable} fullWidth />
            </Stack>
            {multiSite && (
              <SelectField
                size="small"
                label={t('sales.orderDetail.site')}
                value={form.siteId}
                onChange={(e) => setForm((f) => (f ? { ...f, siteId: Number(e.target.value) } : f))}
                disabled={!editable}
                helperText={t('sales.orderDetail.siteHelp')}
              >
                {sites
                  .filter((s) => s.access === 'Write' || s.id === detail.data.order.siteId)
                  .map((s) => (
                    <MenuItem key={s.id} value={s.id}>{s.name}</MenuItem>
                  ))}
              </SelectField>
            )}
            <Stack direction="row" spacing={2}>
              <TextField
                size="small"
                label={t('sales.orderDetail.tracking')}
                value={form.trackingNumber}
                onChange={set('trackingNumber')}
                disabled={!editable}
                fullWidth
                InputProps={{
                  endAdornment: editable && (
                    <InputAdornment position="end">
                      <Tooltip title={t('sales.orderDetail.scanLabel')}>
                        <IconButton size="small" edge="end" onClick={() => setScanOpen(true)}>
                          <QrCodeScannerIcon fontSize="small" />
                        </IconButton>
                      </Tooltip>
                    </InputAdornment>
                  ),
                }}
              />
              <TextField size="small" label={t('sales.orderDetail.carrier')} value={form.carrier} onChange={set('carrier')} disabled={!editable} sx={{ width: 130 }} />
            </Stack>
            {trackingWarning && <Alert severity="warning">{trackingWarning}</Alert>}
            <Stack direction="row" spacing={2}>
              <TextField size="small" type="number" label={t('sales.orderDetail.shipCharged')} value={form.shippingChargedToBuyer} onChange={setNum('shippingChargedToBuyer')} disabled={!editable} />
              <TextField size="small" type="number" label={t('sales.orderDetail.shipCost')} value={form.shippingCost} onChange={setNum('shippingCost')} disabled={!editable} />
              <TextField size="small" type="number" label={t('sales.orderDetail.fees')} value={form.marketplaceFees} onChange={setNum('marketplaceFees')} disabled={!editable} />
            </Stack>
            <TextField size="small" label={t('common.labels.notes')} value={form.notes} onChange={set('notes')} disabled={!editable} multiline minRows={2} />
            {editable && (
              <Button variant="contained" disabled={save.isPending} onClick={() => save.mutate()}>
                {save.isPending ? t('common.states.saving') : t('sales.orderDetail.saveHeader')}
              </Button>
            )}
            {save.error && <Alert severity="error">{(save.error as Error).message}</Alert>}
            </>)}

            {/* What eBay says about the order: its money, ship-to, payout and tracking (issue #308). */}
            {detail.data.order.channel === 'Ebay' && <EbayOrderSection orderId={orderId!} />}
            {isCardNexus && !isPersonal && <CardNexusOrderSection key={orderId} order={detail.data.order} />}

            <Divider />

            {/* Lines */}
            <Typography variant="subtitle1">
              {t('sales.orderDetail.items', {
                n: detail.data.lines.reduce((s, l) => s + l.quantity, 0),
                total: fmt.money(detail.data.lines.reduce((s, l) => s + l.unitSalePrice * l.quantity, 0)),
              })}
            </Typography>
            {detail.data.lines.length > 0 && (
              <Table size="small">
                <TableHead>
                  <TableRow>
                    <TableCell>{t('sales.orderDetail.card')}</TableCell>
                    <TableCell align="right">{t('sales.listings.qty')}</TableCell>
                    <TableCell align="right">{t('common.labels.price')}</TableCell>
                    {editable && <TableCell />}
                  </TableRow>
                </TableHead>
                <TableBody>
                  {detail.data.lines.map((l) => (
                    <TableRow key={l.id}>
                      <TableCell>
                        {l.name}
                        {l.isFoil ? ' ✦' : ''}
                        {l.set ? ` · ${l.set}` : ''}
                        {l.condition ? ` · ${l.condition}` : ''}
                      </TableCell>
                      <TableCell align="right">
                        {l.quantity}
                        {!!l.returned && (
                          <Typography variant="caption" color="warning.main" component="div">
                            {t('sales.orderDetail.returns.lineReturned', { n: fmt.number(l.returned) })}
                          </Typography>
                        )}
                      </TableCell>
                      <TableCell align="right">
                        {fmt.money(l.unitSalePrice)}
                        {!!l.discount && (
                          <Typography variant="caption" color="text.secondary" component="div">
                            {t('sales.orderDetail.lineDiscount', { amount: fmt.money(l.discount) })}
                          </Typography>
                        )}
                      </TableCell>
                      {editable && (
                        <TableCell align="right">
                          {l.stockOut ? (
                            <Tooltip title={t('sales.orderDetail.lineStockOut')}>
                              <span>
                                <IconButton size="small" disabled>
                                  <DeleteIcon fontSize="small" />
                                </IconButton>
                              </span>
                            </Tooltip>
                          ) : (
                            <IconButton size="small" onClick={() => removeLine.mutate(l.id)}>
                              <DeleteIcon fontSize="small" />
                            </IconButton>
                          )}
                        </TableCell>
                      )}
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            )}
            {removeLine.error && <Alert severity="error">{(removeLine.error as Error).message}</Alert>}
            {editable && <AddLineSearch orderId={orderId!} siteId={detail.data.order.siteId} onAdded={invalidate} />}

            {/* Manual orders record how they were paid (store credit and gift cards spend from their balance). */}
            {!isPersonal && detail.data.order.channel === 'Manual' && status !== 'Cancelled' && (
              <>
                <Divider />
                <OrderPaymentsSection
                  orderId={orderId!}
                  detail={detail.data}
                  editable={status === 'Created' || status === 'Packed'}
                  canEdit={can('sales.orders.edit')}
                  onChanged={invalidate}
                />
              </>
            )}

            {/* Shipped / completed orders take returns (OmniCard Server). */}
            {!isPersonal && (status === 'Shipped' || status === 'Completed') && (
              <>
                <OrderReturnsSection orderId={orderId!} detail={detail.data} />
                {(can('sales.orders.edit') || (isCounter && can('sales.counter.refund'))) && (
                  <ReturnButton key={orderId} orderId={orderId!} isCounter={isCounter} />
                )}
              </>
            )}

            <Divider />
            <Stack direction="row" justifyContent="space-between" alignItems="center">
              <Button onClick={onClose}>{t('common.actions.close')}</Button>
              <Stack direction="row" spacing={1}>
                <Button
                  variant="outlined"
                  startIcon={<ReceiptLongIcon />}
                  component="a"
                  href={api.receiptHtmlUrl(orderId!)}
                  target="_blank"
                  rel="noopener"
                >
                  {t('sales.orderDetail.printReceipt')}
                </Button>
                <Button
                  variant="text"
                  size="small"
                  component="a"
                  href={api.receiptPdfUrl(orderId!)}
                  target="_blank"
                  rel="noopener"
                >
                  {t('sales.orderDetail.receiptPdf')}
                </Button>
                {editable && (
                  <Button
                    color="error"
                    startIcon={<DeleteIcon />}
                    disabled={del.isPending}
                    onClick={() => {
                      if (confirm(t('sales.orderDetail.deleteConfirm', { id: orderId }))) del.mutate();
                    }}
                  >
                    {t('sales.orderDetail.deleteOrder')}
                  </Button>
                )}
              </Stack>
            </Stack>
            {del.error && <Alert severity="error">{(del.error as Error).message}</Alert>}
          </Stack>
        )}
      </Box>
      <ScanLabelDialog open={scanOpen} onClose={() => setScanOpen(false)} onCode={(code) => void onLabelScanned(code)} />
    </Drawer>
  );
}
