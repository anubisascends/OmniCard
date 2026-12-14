import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import type { ReportBreakdown } from '../../api/types';

/** Display names for the values reports send as identifiers: games, channels, product types, tenders. */
export function useReportLabels() {
  const { t } = useTranslation();
  const games = useQuery({ queryKey: ['games'], queryFn: () => api.games() });
  const game = (id: string | null) =>
    id === null ? t('reports.sales.none') : (games.data?.find((g) => g.id === id)?.displayName ?? id);
  const category = (key: string | null) =>
    key === null
      ? t('reports.sales.none')
      : key === 'Single'
        ? t('reports.sales.single')
        : t(`inventory.categories.${key}`, { defaultValue: key });
  const channel = (key: string | null) =>
    key === null ? t('reports.sales.noOrder') : t(`common.channels.${key}`, { defaultValue: key });
  const tender = (key: string) => t(`counter.tenders.${key}`, { defaultValue: key });
  const breakdownKey = (breakdown: ReportBreakdown, key: string | null) => {
    switch (breakdown) {
      case 'channel':
        return channel(key);
      case 'game':
        return game(key);
      case 'category':
        return category(key);
      default:
        return key ?? t('reports.sales.none');
    }
  };
  return { game, category, channel, tender, breakdownKey };
}
