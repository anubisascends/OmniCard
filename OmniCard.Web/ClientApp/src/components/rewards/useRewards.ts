import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api } from '../../api/client';
import { useEdition } from '../../context/useEdition';
import { useFormatters } from '../../i18n/format';

/** Whether the store runs a reward program. OmniCard Personal has none (its server answers 404), so it never asks. */
export function useRewardStatus() {
  const { isPersonal } = useEdition();
  const query = useQuery({ queryKey: ['reward-status'], queryFn: api.rewardStatus, enabled: !isPersonal, staleTime: 60_000 });
  return { enabled: !isPersonal && (query.data?.enabled ?? false), allowRedemption: query.data?.allowRedemption ?? false };
}

/** `rewards.<key>` strings that count points: the plural follows the number, the text shows it formatted. */
export function usePointsText() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  return (key: string, points: number, more?: Record<string, string>) =>
    t(`rewards.${key}`, { count: Math.abs(points), points: fmt.number(points), ...more });
}
