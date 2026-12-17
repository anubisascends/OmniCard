/** What the server's `RewardMath` does with points and store credit, for showing a choice before it's sent.
 * The server decides; this only has to agree with it. */

/** Float noise (0.29 * 100 = 28.999…) must not move a floor or a ceiling. */
const tidy = (n: number) => Math.round(n * 1e6) / 1e6;

/** The store credit points make, in whole cents, rounded down. */
export function creditFor(points: number, pointsPerDollar: number): number {
  if (points <= 0 || pointsPerDollar <= 0) return 0;
  return Math.floor(tidy((points * 100) / pointsPerDollar)) / 100;
}

/** The points an amount of credit costs, rounded up. */
export function pointsFor(credit: number, pointsPerDollar: number): number {
  return credit <= 0 ? 0 : Math.ceil(tidy(credit * pointsPerDollar));
}

/** Whole points a department's spend earns at so many dollars a point. */
export function pointsEarned(spend: number, dollarsPerPoint: number): number {
  return dollarsPerPoint > 0 ? Math.floor(tidy(spend / dollarsPerPoint)) : 0;
}
