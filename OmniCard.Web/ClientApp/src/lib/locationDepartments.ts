import type { TFunction } from 'i18next';

/** What a location type can take or refuse (the server's LocationDepartment), in menu order: single cards, then the
 *  retail categories of store products. Labels come from `locations.departments.*`. */
export const LOCATION_DEPARTMENTS = [
  'Singles',
  'SealedTcg',
  'Supplies',
  'BoardGames',
  'MiniaturesAndRpg',
  'SnacksAndBeverages',
  'ApparelAndMerch',
  'Other',
] as const;

/** For pickers that place single cards. */
export const SINGLES: string[] = ['Singles'];

/** A product's department; mirrors the server's LocationDepartments.Of. */
export function departmentOf(product: { category?: string | null; retailCategory?: string | null }): string {
  if (product.category === 'Single') return 'Singles';
  return product.retailCategory || 'SealedTcg';
}

/** The departments among `moving` that a location (by its type) doesn't take. */
export function refusedDepartments(
  location: { disallowedDepartments?: string[] | null },
  moving: readonly string[] | undefined,
): string[] {
  const refused = location.disallowedDepartments ?? [];
  return refused.length === 0 || !moving ? [] : [...new Set(moving)].filter((d) => refused.includes(d));
}

/** "Sealed TCG 10, Supplies 2": the store products a location holds. */
export function departmentCounts(
  location: { productDepartments?: { department: string; quantity: number }[] | null },
  t: TFunction,
  fmt: { number: (n: number) => string },
): string {
  return (location.productDepartments ?? [])
    .map((d) =>
      t('locations.products.departmentCount', {
        department: t(`locations.departments.${d.department}`, { defaultValue: d.department }),
        countText: fmt.number(d.quantity),
      }),
    )
    .join(', ');
}
