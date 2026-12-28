import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { Link as RouterLink } from 'react-router-dom';
import {
  Alert,
  Box,
  Collapse,
  IconButton,
  LinearProgress,
  Link,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Tooltip,
  Typography,
} from '@mui/material';
import ChevronRightIcon from '@mui/icons-material/ChevronRight';
import ExpandMoreIcon from '@mui/icons-material/ExpandMore';
import { api } from '../../api/client';
import type { LocationSummaryDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { useIsPhone } from '../../lib/responsive';
import { useUserPreference } from '../../lib/userPreferences';

/** Everything in a location that isn't a single card (sealed product, supplies…), above its card table. A product opens
 *  in Inventory, where its lots are edited and moved. `lane` narrows it to one lane, like the cards. `only`: the location
 *  doesn't take single cards, so this is the page's one list: always open, in full height. */
export function LocationProductsPanel({
  loc,
  lane,
  only = false,
}: {
  loc: LocationSummaryDto;
  lane: string | null;
  only?: boolean;
}) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const isPhone = useIsPhone();
  const [pref, setPref] = useUserPreference('location.products', { open: true });
  const open = only || pref.open;
  const title = t(only ? 'locations.products.onlyTitle' : 'locations.products.title');
  const products = useQuery({
    // Under ['location', id], so whatever refreshes the location refreshes this too.
    queryKey: ['location', loc.id, 'products'],
    queryFn: () => api.locationProducts(loc.id),
    enabled: open,
  });
  const showLane = loc.lanes.length >= 2;
  const rows = (products.data ?? []).filter((p) => !lane || p.lane?.toUpperCase() === lane.toUpperCase());

  return (
    <Paper variant="outlined" component="section" aria-label={title} sx={only ? { minHeight: 0, overflow: 'auto' } : { flexShrink: 0 }}>
      <Stack direction="row" alignItems="center" spacing={0.5} sx={only ? { px: 2, py: 1 } : { px: 1, py: 0.25 }}>
        {!only && (
          <IconButton
            size="small"
            aria-expanded={open}
            aria-label={t(open ? 'locations.products.hide' : 'locations.products.show')}
            onClick={() => setPref({ open: !open })}
          >
            {open ? <ExpandMoreIcon fontSize="small" /> : <ChevronRightIcon fontSize="small" />}
          </IconButton>
        )}
        <Typography variant="subtitle2">
          {title} · {fmt.number(loc.productCount)}
        </Typography>
      </Stack>
      <Collapse in={open} unmountOnExit>
        {products.isLoading && <LinearProgress />}
        {products.isError && <Alert severity="error">{(products.error as Error).message}</Alert>}
        {products.data && rows.length === 0 && (
          <Typography variant="body2" color="text.secondary" sx={{ px: 2, pb: 1 }}>
            {t(lane ? 'locations.products.noneInLane' : 'locations.products.empty')}
          </Typography>
        )}
        {rows.length > 0 && (
          // The card table below needs its room: a long list scrolls in place.
          <Box sx={only ? undefined : { maxHeight: { xs: 'none', sm: loc.cardCount > 0 ? '30vh' : '50vh' }, overflow: 'auto' }}>
            <Table size="small" stickyHeader>
              <TableHead>
                <TableRow>
                  <TableCell>{t('locations.products.columns.product')}</TableCell>
                  {!isPhone && <TableCell>{t('locations.products.columns.department')}</TableCell>}
                  {showLane && <TableCell>{t('locations.products.columns.lane')}</TableCell>}
                  <TableCell align="right">{t('locations.products.columns.quantity')}</TableCell>
                  {!isPhone && (
                    <>
                      <TableCell align="right">{t('locations.products.columns.cost')}</TableCell>
                      <TableCell align="right">{t('locations.products.columns.shelfPrice')}</TableCell>
                      <TableCell align="right">{t('locations.products.columns.market')}</TableCell>
                    </>
                  )}
                </TableRow>
              </TableHead>
              <TableBody>
                {rows.map((p) => {
                  const department = t(`locations.departments.${p.department}`, { defaultValue: p.department });
                  const details = [isPhone ? department : null, p.brand, p.setName].filter(Boolean).join(' · ');
                  return (
                    <TableRow key={`${p.productId}|${p.lane ?? ''}`} hover>
                      <TableCell>
                        <Tooltip title={t('locations.products.openTitle', { name: p.name })}>
                          <Link component={RouterLink} to={`/inventory/products?product=${p.productId}`} underline="hover" aria-label={p.name}>
                            {p.name}
                          </Link>
                        </Tooltip>
                        {details && (
                          <Typography variant="caption" color="text.secondary" component="div">
                            {details}
                          </Typography>
                        )}
                      </TableCell>
                      {!isPhone && <TableCell>{department}</TableCell>}
                      {showLane && <TableCell>{p.lane ?? '—'}</TableCell>}
                      <TableCell align="right">{fmt.number(p.quantity)}</TableCell>
                      {!isPhone && (
                        <>
                          <TableCell align="right">{p.totalCost == null ? '—' : fmt.money(p.totalCost)}</TableCell>
                          <TableCell align="right">{p.sellPrice == null ? '—' : fmt.money(p.sellPrice)}</TableCell>
                          <TableCell align="right">{p.marketPrice == null ? '—' : fmt.money(p.marketPrice)}</TableCell>
                        </>
                      )}
                    </TableRow>
                  );
                })}
              </TableBody>
            </Table>
          </Box>
        )}
      </Collapse>
    </Paper>
  );
}
