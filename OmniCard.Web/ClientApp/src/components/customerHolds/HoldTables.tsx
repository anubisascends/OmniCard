import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  Box,
  Checkbox,
  Chip,
  Link,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Typography,
} from '@mui/material';
import type { CustomerHoldActionResultDto, CustomerHoldDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import type { CustomerHoldGroup } from '../../lib/customerHolds';
import { CardImage } from '../CardImage';
import { HoldActions } from './HoldActions';
import { HoldStatusChip, HoldTimeChip, printingText, whereText } from './holdBits';

/** One customer's holds: contact details, the holds (tick some to act on only those), and the actions. */
export function CustomerGroup({
  group,
  now,
  withSite,
  onDone,
  onOpenCustomer,
}: {
  group: CustomerHoldGroup;
  now: number;
  withSite: boolean;
  onDone: (r: CustomerHoldActionResultDto) => void;
  onOpenCustomer?: () => void;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const [picked, setPicked] = useState<number[]>([]);
  const live = picked.filter((id) => group.holds.some((h) => h.id === id));
  const target = live.length > 0 ? group.holds.filter((h) => live.includes(h.id)) : group.holds;
  const toggle = (id: number) => setPicked((p) => (p.includes(id) ? p.filter((x) => x !== id) : [...p, id]));
  const total = group.holds.reduce((sum, h) => sum + (h.unitPrice ?? 0) * h.quantity, 0);

  return (
    <Paper variant="outlined">
      <Stack
        direction={{ xs: 'column', md: 'row' }}
        spacing={1}
        alignItems={{ md: 'center' }}
        sx={{ p: 1.5, borderBottom: 1, borderColor: 'divider' }}
      >
        <Box sx={{ flex: 1, minWidth: 0 }}>
          <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
            {onOpenCustomer ? (
              <Link component="button" variant="subtitle1" fontWeight={600} onClick={onOpenCustomer}>
                {group.customerName}
              </Link>
            ) : (
              <Typography variant="subtitle1" fontWeight={600}>
                {group.customerName}
              </Typography>
            )}
            {group.pending > 0 && <Chip size="small" color="info" label={t('sales.holds.pendingCount', { count: group.pending })} />}
            {group.expired > 0 && <Chip size="small" color="error" label={t('sales.holds.expiredCount', { count: group.expired })} />}
          </Stack>
          <Typography variant="body2" color="text.secondary">
            {group.email && (
              <Link href={`mailto:${group.email}`} underline="hover">
                {group.email}
              </Link>
            )}
            {group.email && group.phone && ' · '}
            {group.phone && (
              <Link href={`tel:${group.phone}`} underline="hover">
                {group.phone}
              </Link>
            )}
            {!group.email && !group.phone && t('sales.holds.contact.noContact')}
            {total > 0 && ` · ${t('sales.holds.groupValue', { value: fmt.money(total) })}`}
          </Typography>
          {group.notes && (
            <Typography variant="caption" color="text.secondary">
              {group.notes}
            </Typography>
          )}
        </Box>
        <Box>
          {live.length > 0 && (
            <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 0.5 }}>
              {t('sales.holds.picked', { count: live.length })}
            </Typography>
          )}
          <HoldActions
            holds={target}
            onDone={(r) => {
              setPicked([]);
              onDone(r);
            }}
          />
        </Box>
      </Stack>
      <Box sx={{ overflowX: 'auto' }}>
        <Table size="small">
          <TableHead>
            <TableRow>
              <TableCell padding="checkbox" />
              <TableCell>{t('common.labels.name')}</TableCell>
              <TableCell align="right">{t('common.labels.quantity')}</TableCell>
              <TableCell>{t('common.labels.location')}</TableCell>
              <TableCell align="right">{t('common.labels.price')}</TableCell>
              <TableCell>{t('common.labels.status')}</TableCell>
              <TableCell>{t('sales.holds.time.column')}</TableCell>
              <TableCell>{t('sales.holds.contacted')}</TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            {group.holds.map((h) => (
              <TableRow key={h.id} hover selected={live.includes(h.id)}>
                <TableCell padding="checkbox">
                  <Checkbox size="small" checked={live.includes(h.id)} disabled={!h.canWrite} onChange={() => toggle(h.id)} />
                </TableCell>
                <TableCell>
                  <Stack direction="row" spacing={1} alignItems="center">
                    {h.imageUri && (
                      <Box sx={{ width: 32, flexShrink: 0 }}>
                        <CardImage src={h.imageUri} alt={h.name} foil={h.isFoil} />
                      </Box>
                    )}
                    <Box>
                      <Typography variant="body2">{h.name}</Typography>
                      <Typography variant="caption" color="text.secondary">
                        {printingText(t, h)}
                        {h.priority !== 'Normal' && ` · ${t(`buyList.priority.${h.priority}`)}`}
                      </Typography>
                    </Box>
                  </Stack>
                </TableCell>
                <TableCell align="right">{fmt.number(h.quantity)}</TableCell>
                <TableCell>{whereText(t, h, withSite)}</TableCell>
                <TableCell align="right">{h.unitPrice ? fmt.money(h.unitPrice) : '—'}</TableCell>
                <TableCell>
                  <HoldStatusChip hold={h} />
                </TableCell>
                <TableCell>
                  <HoldTimeChip hold={h} now={now} />
                </TableCell>
                <TableCell>
                  {h.lastContactedAt ? (
                    <Typography variant="caption" title={h.contactNote ?? undefined}>
                      {t('sales.holds.contactedAt', { when: fmt.dateTime(h.lastContactedAt), count: h.contactCount })}
                    </Typography>
                  ) : (
                    '—'
                  )}
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </Box>
    </Paper>
  );
}

/** Holds that ended: fulfilled, released or cancelled, newest first. */
export function HistoryTable({
  holds,
  withSite,
  onOrder,
  showCustomer = true,
}: {
  holds: CustomerHoldDto[];
  withSite: boolean;
  onOrder: (id: number) => void;
  showCustomer?: boolean;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const ended = [...holds].filter((h) => !h.active).sort((a, b) => (b.resolvedAt ?? '').localeCompare(a.resolvedAt ?? ''));
  if (ended.length === 0)
    return (
      <Typography color="text.secondary" sx={{ p: 2 }}>
        {t('sales.holds.noHistory')}
      </Typography>
    );
  return (
    <Paper variant="outlined" sx={{ overflowX: 'auto' }}>
      <Table size="small">
        <TableHead>
          <TableRow>
            <TableCell>{t('sales.holds.resolvedAt')}</TableCell>
            {showCustomer && <TableCell>{t('sales.holds.customer')}</TableCell>}
            <TableCell>{t('common.labels.name')}</TableCell>
            <TableCell align="right">{t('common.labels.quantity')}</TableCell>
            {withSite && <TableCell>{t('sales.holds.site')}</TableCell>}
            <TableCell>{t('common.labels.status')}</TableCell>
            <TableCell>{t('common.labels.note')}</TableCell>
          </TableRow>
        </TableHead>
        <TableBody>
          {ended.map((h) => (
            <TableRow key={h.id}>
              <TableCell>{h.resolvedAt ? fmt.dateTime(h.resolvedAt) : '—'}</TableCell>
              {showCustomer && <TableCell>{h.customerName}</TableCell>}
              <TableCell>
                <Typography variant="body2">{h.name}</Typography>
                <Typography variant="caption" color="text.secondary">
                  {printingText(t, h)}
                </Typography>
              </TableCell>
              <TableCell align="right">{fmt.number(h.quantity)}</TableCell>
              {withSite && <TableCell>{h.siteName}</TableCell>}
              <TableCell>
                <Stack direction="row" spacing={1} alignItems="center">
                  <HoldStatusChip hold={h} />
                  {h.orderId != null && (
                    <Link component="button" variant="body2" onClick={() => onOrder(h.orderId!)}>
                      {t('sales.holds.order', { id: h.orderId })}
                    </Link>
                  )}
                </Stack>
              </TableCell>
              <TableCell>
                <Typography variant="caption">
                  {[h.resolvedNote, h.resolvedByName].filter(Boolean).join(' — ')}
                </Typography>
              </TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </Paper>
  );
}
