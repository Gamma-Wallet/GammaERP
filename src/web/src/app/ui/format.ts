import { signal } from '@angular/core';
import { language } from '../core/i18n';

// How the screens write dates and numbers: as the company's country does (its language in its country, e.g. sq-AL 22.12.2026 and 1 234,56,
// en-IE 22/12/2026 and 1,234.56), given by the server for each workplace. Before sign-in, or for a company without a country, the British way.
const FALLBACK = 'en-GB';
const locale = signal(FALLBACK);

/** The locale the screens write values in. Read inside a computed or a template, so they follow when the workplace changes. */
export function formatLocale(): string {
  return locale();
}

/** Uses the workplace's locale; a tag without a country, or one the browser does not know, keeps the British way. */
export function setFormatLocale(tag: string | null | undefined): void {
  const known = tag && /^[a-z]{2,3}-[A-Z]{2}$/.test(tag) && Intl.DateTimeFormat.supportedLocalesOf(tag).length ? tag : FALLBACK;
  locale.set(known);
}

const numbers = new Map<string, Intl.NumberFormat>();
const dates = new Map<string, Intl.DateTimeFormat>();

/** A number with a fixed count of decimals (amounts 2, quantities as the unit says); empty for null. */
export function formatNumber(value: number | string | null | undefined, decimals = 2): string {
  const tag = locale();
  if (value === null || value === undefined || value === '') {
    return '';
  }
  const n = typeof value === 'number' ? value : Number(value);
  if (!Number.isFinite(n)) {
    return String(value);
  }
  const key = `${tag}|${decimals}`;
  let format = numbers.get(key);
  if (!format) {
    format = new Intl.NumberFormat(tag, { minimumFractionDigits: decimals, maximumFractionDigits: decimals });
    numbers.set(key, format);
  }
  return format.format(n);
}

function dateFormat(withTime: boolean): Intl.DateTimeFormat {
  const tag = locale();
  const key = `${tag}|${withTime}`;
  let format = dates.get(key);
  if (!format) {
    format = new Intl.DateTimeFormat(tag, withTime
      ? { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' }
      : { day: '2-digit', month: '2-digit', year: 'numeric' });
    dates.set(key, format);
  }
  return format;
}

/** A date ("2026-10-30") or a moment, as the screens show it; the text itself when it is not one. */
export function formatDate(value: string | Date | null | undefined, withTime = false): string {
  const format = dateFormat(withTime);
  if (!value) {
    return '';
  }
  // A bare date is a calendar day, not midnight UTC: read it as local so it never shows as the day before.
  const date = value instanceof Date ? value : /^\d{4}-\d{2}-\d{2}$/.test(value) ? new Date(`${value}T00:00:00`) : new Date(value);
  return Number.isNaN(date.getTime()) ? String(value) : format.format(date);
}

/**
 * Reads a date typed in the workplace's way (22.12.2026, 22/12/2026, 2026-12-22…) back to "2026-12-22"; null when it is not a real day.
 * The order of day, month and year is the locale's own, taken from how it writes a known day.
 */
export function parseDate(text: string): string | null {
  const parts = text.trim().split(/[^0-9]+/).filter(Boolean);
  if (parts.length !== 3) {
    return null;
  }
  const iso = parts[0].length === 4;
  const order = iso ? ['year', 'month', 'day'] : dateFormat(false).formatToParts(new Date(2033, 10, 22)).map(p => p.type).filter(t => t === 'day' || t === 'month' || t === 'year');
  const at = (type: string) => Number(parts[order.indexOf(type)]);
  let year = at('year');
  if (parts[order.indexOf('year')].length === 2) {
    year += 2000;
  }
  const month = at('month');
  const day = at('day');
  const date = new Date(year, month - 1, day);
  if (year < 1900 || year > 2999 || date.getFullYear() !== year || date.getMonth() !== month - 1 || date.getDate() !== day) {
    return null;
  }
  return `${year}-${String(month).padStart(2, '0')}-${String(day).padStart(2, '0')}`;
}

/** A change as a signed percentage, e.g. +12.5%. */
export function formatChange(percent: number): string {
  const sign = percent > 0 ? '+' : percent < 0 ? '−' : '';
  return `${sign}${formatNumber(Math.abs(percent), 1)}%`;
}

/** A translated text ({"en": "…", "sq": "…"}) in the language, else English, else any; a plain text as it is. */
export function textIn(value: Record<string, string> | string | null | undefined, code = language()): string {
  if (!value) {
    return '';
  }
  if (typeof value === 'string') {
    return value;
  }
  return value[code] ?? value['en'] ?? Object.values(value)[0] ?? '';
}
