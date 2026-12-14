/** Date ranges for the Reports page, as yyyy-MM-dd days in the browser's time zone. */

export type RangePreset =
  | 'today'
  | 'yesterday'
  | 'thisWeek'
  | 'lastWeek'
  | 'thisMonth'
  | 'lastMonth'
  | 'thisYear'
  | 'lastYear'
  | 'custom';

export const RANGE_PRESETS: RangePreset[] = [
  'today',
  'yesterday',
  'thisWeek',
  'lastWeek',
  'thisMonth',
  'lastMonth',
  'thisYear',
  'lastYear',
  'custom',
];

const pad = (n: number) => String(n).padStart(2, '0');

/** A day as yyyy-MM-dd (the API's DateOnly). */
export function dayString(d: Date): string {
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
}

/** A yyyy-MM-dd day as a local Date (not UTC midnight, which shows as the day before west of Greenwich). */
export function parseDay(day: string): Date {
  const [y, m, d] = day.split('-').map(Number);
  return new Date(y, (m ?? 1) - 1, d ?? 1);
}

function addDays(d: Date, days: number): Date {
  const r = new Date(d);
  r.setDate(r.getDate() + days);
  return r;
}

/** Monday of the week holding d (weeks start on Monday, like the server's). */
function weekStart(d: Date): Date {
  return addDays(d, -((d.getDay() + 6) % 7));
}

/** The first and last day of a preset range (both included). */
export function presetRange(preset: Exclude<RangePreset, 'custom'>, now = new Date()): { from: string; to: string } {
  const today = new Date(now.getFullYear(), now.getMonth(), now.getDate());
  switch (preset) {
    case 'today':
      return { from: dayString(today), to: dayString(today) };
    case 'yesterday': {
      const y = addDays(today, -1);
      return { from: dayString(y), to: dayString(y) };
    }
    case 'thisWeek':
      return { from: dayString(weekStart(today)), to: dayString(today) };
    case 'lastWeek': {
      const start = addDays(weekStart(today), -7);
      return { from: dayString(start), to: dayString(addDays(start, 6)) };
    }
    case 'thisMonth':
      return { from: dayString(new Date(today.getFullYear(), today.getMonth(), 1)), to: dayString(today) };
    case 'lastMonth': {
      const start = new Date(today.getFullYear(), today.getMonth() - 1, 1);
      return { from: dayString(start), to: dayString(new Date(today.getFullYear(), today.getMonth(), 0)) };
    }
    case 'thisYear':
      return { from: dayString(new Date(today.getFullYear(), 0, 1)), to: dayString(today) };
    case 'lastYear':
      return {
        from: dayString(new Date(today.getFullYear() - 1, 0, 1)),
        to: dayString(new Date(today.getFullYear() - 1, 11, 31)),
      };
  }
}
