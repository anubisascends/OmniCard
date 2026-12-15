import { useTranslation } from 'react-i18next';
import { Box, Chip, Table, TableBody, TableCell, TableHead, TableRow, Typography } from '@mui/material';
import type { RepriceRunLineDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';

const OUTCOME_COLOR = { changed: 'success', manual: 'info', failed: 'error' } as const;

/** The lines of an applied reprice: what changed, what to type in on TCGplayer, and what failed (with why). */
export function RepriceRunLines({ lines }: { lines: RepriceRunLineDto[] }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  if (lines.length === 0) return null;
  return (
    <Box sx={{ maxHeight: 420, overflow: 'auto' }}>
      <Table size="small" stickyHeader>
        <TableHead>
          <TableRow>
            <TableCell>{t('common.labels.name')}</TableCell>
            <TableCell>{t('common.labels.channel')}</TableCell>
            <TableCell align="right">{t('common.labels.quantity')}</TableCell>
            <TableCell align="right">{t('sales.pricing.reprice.was')}</TableCell>
            <TableCell align="right">{t('sales.pricing.reprice.new')}</TableCell>
            <TableCell>{t('sales.pricing.reprice.outcome')}</TableCell>
          </TableRow>
        </TableHead>
        <TableBody>
          {lines.map((l) => (
            <TableRow key={`${l.kind}:${l.id}`}>
              <TableCell>
                {l.name}
                <Typography variant="caption" color="text.secondary" display="block">
                  {[l.setCode?.toUpperCase(), l.number ? `#${l.number}` : null, l.condition, l.foil ? t('common.labels.foil') : null, l.ruleName]
                    .filter(Boolean)
                    .join(' · ')}
                </Typography>
              </TableCell>
              <TableCell>
                {l.channel ? t(`common.channels.${l.channel}`) : t('sales.pricing.reprice.shelfPrice')}
              </TableCell>
              <TableCell align="right">{l.quantity > 0 ? fmt.number(l.quantity) : ''}</TableCell>
              <TableCell align="right">{fmt.money(l.oldPrice)}</TableCell>
              <TableCell align="right">{fmt.money(l.newPrice)}</TableCell>
              <TableCell>
                <Chip size="small" color={OUTCOME_COLOR[l.outcome]} label={t(`sales.pricing.reprice.outcomes.${l.outcome}`)} />
                {l.error && (
                  <Typography variant="caption" color="error" display="block">
                    {l.error}
                  </Typography>
                )}
              </TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </Box>
  );
}
