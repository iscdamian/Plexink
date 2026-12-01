import { describe, expect, it } from 'vitest';
import type { Slot } from './api/types';
import { findSlot, groupSlotsByDay } from './slots';
import { localDate, localTime, zonedToUtc } from './datetime';

const slot = (startsAt: string, timeZone: string, locationId = 'loc'): Slot => ({
  locationId,
  locationName: 'Studio',
  city: 'X',
  date: '',
  startsAt,
  endsAt: startsAt,
  timeZone,
});

describe('slot grouping', () => {
  it('groups by the local day of each slot time zone, sorted', () => {
    const slots = [
      slot('2026-12-05T01:00:00Z', 'America/Chicago'), // Dec 4, 19:00 in Chicago
      slot('2026-12-04T16:00:00Z', 'America/Chicago'), // Dec 4, 10:00
      slot('2026-12-05T16:00:00Z', 'America/Mexico_City'), // Dec 5, 10:00
    ];
    const days = groupSlotsByDay(slots);
    expect(days.map((d) => d.date)).toEqual(['2026-12-04', '2026-12-05']);
    expect(days[0]?.slots.map((s) => localTime(s.startsAt, s.timeZone))).toEqual(['10:00', '19:00']);
  });

  it('finds an exact slot regardless of ISO offset format', () => {
    const slots = [slot('2026-12-04T16:00:00+00:00', 'America/Chicago', 'a')];
    expect(findSlot(slots, '2026-12-04T10:00:00-06:00')).toBeDefined();
    expect(findSlot(slots, '2026-12-04T16:00:00Z', 'b')).toBeUndefined();
  });
});

describe('time zone conversion', () => {
  it('converts wall-clock time to UTC across DST', () => {
    expect(zonedToUtc('2026-07-01', '10:00', 'America/Chicago').toISOString()).toBe('2026-07-01T15:00:00.000Z');
    expect(zonedToUtc('2026-12-01', '10:00', 'America/Chicago').toISOString()).toBe('2026-12-01T16:00:00.000Z');
    expect(zonedToUtc('2026-12-01', '10:00', 'America/Mexico_City').toISOString()).toBe('2026-12-01T16:00:00.000Z');
    expect(localDate('2026-12-01T05:30:00Z', 'America/Los_Angeles')).toBe('2026-11-30');
  });
});
