import { useQuery } from '@tanstack/react-query';
import { api } from '../api/client';
import type { BulkPricingRuleDto } from '../api/types';

export const BULK_PRICING_QUERY_KEY = ['bulk-pricing'] as const;

/** The bulk pricing rules (Settings ▸ Pricing ▸ Bulk pricing); empty while loading or when none are set. */
export function useBulkRules(): BulkPricingRuleDto[] {
  const q = useQuery({ queryKey: BULK_PRICING_QUERY_KEY, queryFn: api.bulkPricing, staleTime: 5 * 60_000, retry: false });
  return q.data?.rules ?? [];
}

const same = (a: string | null | undefined, b: string | null | undefined) =>
  (a ?? '').trim().toLowerCase() === (b ?? '').trim().toLowerCase();

/**
 * The rule covering a copy — mirrors the server's `BulkRules.RuleFor`: the game's rule for the copy's foil type,
 * then the game's non-foil / any-foil rule, then the same two for all games.
 */
export function bulkRuleFor(
  rules: BulkPricingRuleDto[],
  game: string,
  isFoil: boolean,
  foilType?: string | null,
): BulkPricingRuleDto | undefined {
  for (const g of [game, null]) {
    const ofGame = rules.filter((r) => (g === null ? r.game == null : same(r.game, g)));
    if (isFoil && foilType?.trim()) {
      const typed = ofGame.find((r) => r.finish === 'FoilType' && same(r.foilType, foilType));
      if (typed) return typed;
    }
    const plain = ofGame.find((r) => r.finish === (isFoil ? 'Foil' : 'NonFoil'));
    if (plain) return plain;
  }
  return undefined;
}

/** Whether a copy priced `price` (null/≤0 = unpriced) is bulk, and the rule saying so. */
export function bulkVerdict(
  rules: BulkPricingRuleDto[],
  game: string,
  isFoil: boolean,
  foilType: string | null | undefined,
  price: number | null | undefined,
): BulkPricingRuleDto | undefined {
  const rule = bulkRuleFor(rules, game, isFoil, foilType);
  if (!rule) return undefined;
  return price == null || price <= 0 || price < rule.threshold ? rule : undefined;
}
