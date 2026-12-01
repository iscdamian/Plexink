import { describe, expect, it } from 'vitest';
import { buildBookingLink, parseBookingLink } from './deeplink';

const SVC = '0b6c1a52-0d9a-4f3e-9a51-6f0f4a3a1c11';
const LOC = '7d2f9c11-2b3c-4d5e-8f90-112233445566';

describe('booking deep links', () => {
  it('round-trips service, location and exact start', () => {
    const link = buildBookingLink('https://plexink.app', 'ana-ink', { service: SVC, location: LOC, start: '2026-12-04T10:00:00-06:00' });
    expect(link).toBe(`https://plexink.app/ana-ink/book?service=${SVC}&location=${LOC}&start=2026-12-04T16%3A00%3A00Z`);
    expect(parseBookingLink(new URL(link).search)).toEqual({ service: SVC, location: LOC, start: '2026-12-04T16:00:00.000Z' });
  });

  it('falls back to a date when no start is given', () => {
    const link = buildBookingLink('http://localhost:5174', 'ana', { service: SVC, date: '2026-12-24' });
    expect(parseBookingLink(new URL(link).searchParams)).toEqual({ service: SVC, date: '2026-12-24' });
  });

  it('drops malformed values', () => {
    expect(parseBookingLink('?service=nope&location=123&start=tomorrow&date=2026-13-45')).toEqual({});
  });
});
