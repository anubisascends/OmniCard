/** The counter-offer as an amount, or null when CardNexus wouldn't take it. */
export function counterAmount(text: string, min: number, max: number): number | null {
  const value = text.trim().replace(',', '.');
  if (!/^\d+(\.\d{1,2})?$/.test(value)) return null;
  const amount = Number(value);
  return amount >= min && amount <= max ? amount : null;
}

/** How far below the full price an offer is, 0 to 1. */
export const discountOf = (offered: number, original: number) => (original > 0 ? Math.max(0, 1 - offered / original) : 0);
