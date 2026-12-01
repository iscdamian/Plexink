import type { Slot } from './api/types';
import { localDate } from './datetime';

export interface SlotDay {
  date: string;
  slots: Slot[];
}

/** Groups slots by their local calendar day in the slot's own time zone, sorted by start. */
export function groupSlotsByDay(slots: Slot[]): SlotDay[] {
  const byDay = new Map<string, Slot[]>();
  for (const slot of [...slots].sort((a, b) => Date.parse(a.startsAt) - Date.parse(b.startsAt))) {
    const day = localDate(slot.startsAt, slot.timeZone);
    const list = byDay.get(day);
    if (list) list.push(slot);
    else byDay.set(day, [slot]);
  }
  return [...byDay.entries()].sort(([a], [b]) => a.localeCompare(b)).map(([date, list]) => ({ date, slots: list }));
}

export function slotsOnDay(slots: Slot[], date: string): Slot[] {
  return groupSlotsByDay(slots).find((d) => d.date === date)?.slots ?? [];
}

export function findSlot(slots: Slot[], start: string, locationId?: string): Slot | undefined {
  const t = Date.parse(start);
  return slots.find((s) => Date.parse(s.startsAt) === t && (!locationId || s.locationId === locationId));
}
