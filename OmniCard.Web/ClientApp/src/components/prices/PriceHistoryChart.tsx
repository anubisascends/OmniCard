import { useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { useQuery } from '@tanstack/react-query';
import { Box, CircularProgress, Stack, Typography, useTheme } from '@mui/material';
import { LineChart } from '@mui/x-charts';
import { api } from '../../api/client';
import type { PricePointDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';

/** What to chart: a store product (sealed or single), or a printing by game + catalog card id + finish. */
export type PriceHistoryTarget = { productId: number } | { game: string; cardId: string; foil: boolean };

/** A day ("2026-12-14") as a local date, so the chart and the formatter show the same day in every time zone. */
export function dayToDate(day: string): Date {
  const [y, m, d] = day.split('-').map(Number);
  return new Date(y, (m ?? 1) - 1, d ?? 1);
}

/** The stored price series of an item plus its catalog price now, as steps (a price holds until it moves). */
export function PriceHistoryChart({ target, height = 200 }: { target: PriceHistoryTarget; height?: number }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const theme = useTheme();
  const params = 'productId' in target ? { productId: target.productId } : target;
  const query = useQuery({
    queryKey: ['priceHistory', params],
    queryFn: () => api.priceHistory(params),
    staleTime: 5 * 60_000,
    retry: false,
  });

  const points = useMemo(() => {
    const data = query.data;
    if (!data) return [] as PricePointDto[];
    const list = [...data.points];
    const last = list[list.length - 1];
    // The catalog's price now closes the series, unless the last stored step already says it.
    if (data.current && (!last || last.date < data.current.date) && (last?.market !== data.current.market || last?.low !== data.current.low))
      list.push(data.current);
    else if (data.current && last && last.date < data.current.date) list.push({ ...last, date: data.current.date });
    return list;
  }, [query.data]);

  if (query.isLoading)
    return (
      <Box sx={{ display: 'flex', justifyContent: 'center', py: 2 }}>
        <CircularProgress size={20} />
      </Box>
    );
  if (query.isError || points.length === 0)
    return (
      <Typography variant="body2" color="text.secondary">
        {t('collection.prices.noHistory')}
      </Typography>
    );

  const firstMarket = points.find((p) => p.market != null)?.market ?? null;
  const lastMarket = [...points].reverse().find((p) => p.market != null)?.market ?? null;
  const change = firstMarket && lastMarket != null ? (lastMarket - firstMarket) / firstMarket : null;
  const hasLow = points.some((p) => p.low != null);
  const dates = points.map((p) => dayToDate(p.date));

  return (
    <Stack spacing={0.5}>
      <Typography variant="caption" color="text.secondary">
        {t('collection.prices.since', { date: fmt.date(dates[0]) })}
        {change != null && points.length > 1 && (
          <Box component="span" sx={{ ml: 1, color: change > 0 ? 'success.main' : change < 0 ? 'error.main' : undefined }}>
            {t('collection.prices.change', {
              from: fmt.money(firstMarket, 'USD'),
              to: fmt.money(lastMarket, 'USD'),
              percent: fmt.percent(change),
            })}
          </Box>
        )}
      </Typography>
      {points.length === 1 ? (
        <Typography variant="body2">
          {t('collection.prices.onlyOne', { price: fmt.money(points[0].market ?? points[0].low, 'USD') })}
        </Typography>
      ) : (
        <LineChart
          height={height}
          xAxis={[
            {
              scaleType: 'time',
              data: dates,
              // Ticks are short (Dec 14); the tooltip gives the whole date.
              valueFormatter: (d: Date, c: { location: string }) =>
                c.location === 'tick' ? fmt.date(d, { month: 'short', day: 'numeric' }) : fmt.date(d),
            },
          ]}
          yAxis={[{ valueFormatter: (v: number) => fmt.money(v, 'USD') }]}
          series={[
            {
              data: points.map((p) => p.market),
              label: t('collection.prices.market'),
              curve: 'stepAfter',
              showMark: points.length <= 30,
              connectNulls: true,
              valueFormatter: (v: number | null) => (v == null ? '' : fmt.money(v, 'USD')),
            },
            ...(hasLow
              ? [
                  {
                    data: points.map((p) => p.low),
                    label: t('collection.prices.low'),
                    curve: 'stepAfter' as const,
                    showMark: false,
                    connectNulls: true,
                    valueFormatter: (v: number | null) => (v == null ? '' : fmt.money(v, 'USD')),
                  },
                ]
              : []),
          ]}
          grid={{ horizontal: true }}
          margin={{ top: hasLow ? 36 : 12, right: 12, left: 60, bottom: 28 }}
          slotProps={{ legend: { hidden: !hasLow } }}
          sx={{ '& .MuiChartsGrid-line': { stroke: theme.palette.divider } }}
        />
      )}
    </Stack>
  );
}
