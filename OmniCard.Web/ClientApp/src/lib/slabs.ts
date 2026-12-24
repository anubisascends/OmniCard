/** Grading companies, as the server names them. Certificates can be checked with PSA only. */
export const GRADING_COMPANIES = ['Psa', 'Bgs', 'Cgc', 'Sgc', 'Tag', 'Other'] as const;
export const VERIFIABLE_COMPANY = 'Psa';

/** Where a user gets a PSA API token (their terms come first). */
export const PSA_TOKEN_URL = 'https://www.psacard.com/publicapi/accepteula';

/** The company's own page about a certificate, or null when there isn't a known one. */
export function certUrl(company: string, certNumber?: string | null): string | null {
  return company === VERIFIABLE_COMPANY && certNumber ? `https://www.psacard.com/cert/${encodeURIComponent(certNumber)}` : null;
}

/** Whether a typed grade can be saved: 1–10, or a word such as "Authentic" (as the server checks). */
export function isValidGrade(grade: string): boolean {
  const text = grade.trim();
  if (!text || text.length > 16) return false;
  const n = Number(text);
  return Number.isNaN(n) || (n >= 1 && n <= 10);
}
