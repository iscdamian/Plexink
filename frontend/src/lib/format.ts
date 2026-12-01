// Locale-aware formatting. Money is always integer minor units (no float arithmetic on amounts).

function fractionDigits(currency: string): number {
  try {
    return new Intl.NumberFormat('en-US', { style: 'currency', currency }).resolvedOptions().maximumFractionDigits ?? 2;
  } catch {
    return 2;
  }
}

export function formatMoney(minor: number, currency: string, locale: string): string {
  const digits = fractionDigits(currency);
  const factor = 10 ** digits;
  const major = minor / factor;
  const whole = Number.isInteger(major);
  return new Intl.NumberFormat(locale, {
    style: 'currency',
    currency,
    currencyDisplay: currency === 'MXN' && locale.startsWith('en') ? 'code' : 'symbol',
    minimumFractionDigits: whole ? 0 : digits,
    maximumFractionDigits: digits,
  }).format(major);
}

/** Parses a typed amount ("1,250.5", "$300", "1250,50") into minor units without floats. Returns null if invalid. */
export function parseMoney(input: string, currency = 'USD'): number | null {
  const digits = fractionDigits(currency);
  let s = input.trim().replace(/[^\d.,-]/g, '');
  if (!s || s.startsWith('-')) return null;
  const lastSep = Math.max(s.lastIndexOf('.'), s.lastIndexOf(','));
  let intPart = s;
  let fracPart = '';
  if (lastSep >= 0 && s.length - lastSep - 1 <= digits && s.length - lastSep - 1 > 0) {
    intPart = s.slice(0, lastSep);
    fracPart = s.slice(lastSep + 1);
  } else if (lastSep === s.length - 1) {
    intPart = s.slice(0, -1);
  }
  intPart = intPart.replace(/[.,]/g, '');
  s = intPart || '0';
  if (!/^\d+$/.test(s) || !/^\d*$/.test(fracPart)) return null;
  const minor = Number(s) * 10 ** digits + Number(fracPart.padEnd(digits, '0') || '0');
  return Number.isSafeInteger(minor) ? minor : null;
}

/** Minor units → plain editable string ("1250.5" → "1250.50"). */
export function minorToInput(minor: number | undefined | null, currency = 'USD'): string {
  if (minor === undefined || minor === null) return '';
  const digits = fractionDigits(currency);
  const factor = 10 ** digits;
  const whole = Math.trunc(minor / factor);
  const frac = minor % factor;
  return frac === 0 ? String(whole) : `${whole}.${String(frac).padStart(digits, '0')}`;
}

export function formatDateOnly(date: string, locale: string, options: Intl.DateTimeFormatOptions = { dateStyle: 'medium' }): string {
  return new Intl.DateTimeFormat(locale, { ...options, timeZone: 'UTC' }).format(new Date(`${date}T00:00:00Z`));
}

export function formatTime(iso: string, timeZone: string, locale: string): string {
  return new Intl.DateTimeFormat(locale, { hour: 'numeric', minute: '2-digit', timeZone }).format(new Date(iso));
}

export function formatDateTime(iso: string, timeZone: string, locale: string): string {
  return new Intl.DateTimeFormat(locale, {
    weekday: 'short',
    month: 'short',
    day: 'numeric',
    hour: 'numeric',
    minute: '2-digit',
    timeZone,
  }).format(new Date(iso));
}

export function formatRelative(iso: string, locale: string, now = Date.now()): string {
  const diff = Date.parse(iso) - now;
  const rtf = new Intl.RelativeTimeFormat(locale, { numeric: 'auto' });
  const abs = Math.abs(diff);
  if (abs < 60_000) return rtf.format(Math.round(diff / 1000), 'second');
  if (abs < 3_600_000) return rtf.format(Math.round(diff / 60_000), 'minute');
  if (abs < 86_400_000) return rtf.format(Math.round(diff / 3_600_000), 'hour');
  return rtf.format(Math.round(diff / 86_400_000), 'day');
}

/** Human label for a time zone, e.g. "Central Standard Time". */
export function tzLabel(timeZone: string, locale: string, at = new Date()): string {
  try {
    const part = new Intl.DateTimeFormat(locale, { timeZone, timeZoneName: 'long' })
      .formatToParts(at)
      .find((p) => p.type === 'timeZoneName');
    return part?.value ?? timeZone;
  } catch {
    return timeZone;
  }
}

export function formatDuration(minutes: number): string {
  const h = Math.floor(minutes / 60);
  const m = minutes % 60;
  if (h === 0) return `${m} min`;
  return m === 0 ? `${h} h` : `${h} h ${m} min`;
}
