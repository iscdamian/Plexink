import { isDateOnly } from './datetime';

export interface BookingPreselect {
  service?: string;
  location?: string;
  /** Exact slot start (UTC ISO instant). */
  start?: string;
  /** A day to open on (YYYY-MM-DD), when no exact start is given. */
  date?: string;
}

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** Builds the shareable booking link, e.g. https://plexink.app/ana/book?service=…&location=…&start=2026-12-04T16:00:00Z */
export function buildBookingLink(origin: string, slug: string, preselect: BookingPreselect = {}): string {
  const url = new URL(`/${encodeURIComponent(slug)}/book`, origin);
  if (preselect.service) url.searchParams.set('service', preselect.service);
  if (preselect.location) url.searchParams.set('location', preselect.location);
  if (preselect.start) url.searchParams.set('start', new Date(preselect.start).toISOString().replace('.000Z', 'Z'));
  else if (preselect.date) url.searchParams.set('date', preselect.date);
  return url.toString();
}

/** Reads and validates booking preselection from a query string; invalid values are dropped. */
export function parseBookingLink(search: string | URLSearchParams): BookingPreselect {
  const params = typeof search === 'string' ? new URLSearchParams(search) : search;
  const out: BookingPreselect = {};
  const service = params.get('service');
  const location = params.get('location');
  const start = params.get('start');
  const date = params.get('date');
  if (service && GUID.test(service)) out.service = service;
  if (location && GUID.test(location)) out.location = location;
  if (start && /^\d{4}-\d{2}-\d{2}T/.test(start) && !Number.isNaN(Date.parse(start))) out.start = new Date(start).toISOString();
  if (!out.start && isDateOnly(date)) out.date = date;
  return out;
}
