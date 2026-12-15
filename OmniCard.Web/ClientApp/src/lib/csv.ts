/** A CSV cell value: numbers are written as they are (invariant, no grouping), null/undefined as empty. */
export type CsvValue = string | number | boolean | null | undefined;

/** One CSV cell, escaped like the server's: quoted when it holds a comma, quote or line break, and a text that
 * starts with = + - @ (and isn't a plain number) gets a leading apostrophe so a spreadsheet never runs it. */
export function csvCell(value: CsvValue): string {
  if (value === null || value === undefined) return '';
  let text = typeof value === 'number' ? (Number.isFinite(value) ? String(value) : '') : String(value);
  if (typeof value === 'string' && /^[=+\-@]/.test(text) && !/^-?\d+(\.\d+)?$/.test(text)) text = `'${text}`;
  return /[",\r\n]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text;
}

/** The text of a CSV file: a header row, then the rows. */
export function toCsv(header: string[], rows: CsvValue[][]): string {
  return [header, ...rows].map((row) => row.map(csvCell).join(',')).join('\r\n') + '\r\n';
}

/** Saves a CSV file in the browser (with a BOM so spreadsheet apps read it as UTF-8). */
export function downloadCsv(fileName: string, header: string[], rows: CsvValue[][]): void {
  const blob = new Blob(['﻿', toCsv(header, rows)], { type: 'text/csv;charset=utf-8' });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = fileName;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

/** A money amount for a CSV: two decimals, no currency sign or grouping (so spreadsheets read it as a number). */
export const csvMoney = (value: number | null | undefined): string =>
  value === null || value === undefined ? '' : value.toFixed(2);
