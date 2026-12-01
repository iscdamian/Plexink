import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Plane, Plus, Trash2 } from 'lucide-react';
import { useState } from 'react';
import { Button, Card, Input, Notice, SectionTitle, Select, Spinner } from '@/components/ui/primitives';
import { api } from '@/lib/api/api';
import { ApiError } from '@/lib/api/client';
import type { DayOfWeek, Location, Rule } from '@/lib/api/types';
import { errorMessage } from '@/lib/i18n/errors';
import { useT } from '@/lib/i18n/I18nProvider';
import { showToast } from '@/lib/toast';
import { keys, useLocations } from '../hooks';

const DAYS: DayOfWeek[] = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'];

interface Row {
  key: string;
  day: DayOfWeek;
  start: string; // HH:mm
  end: string;
}
interface Group {
  key: string;
  locationId: string;
  trip: boolean;
  validFrom: string;
  validUntil: string;
  label: string;
  rows: Row[];
}

let seq = 0;
const nextKey = () => `k${++seq}`;
const hhmm = (time: string) => time.slice(0, 5);

/** Groups the flat rule list into weekly hours per location and trips (same location + date range + label). */
export function groupRules(rules: Rule[]): Group[] {
  const groups = new Map<string, Group>();
  for (const r of rules) {
    const trip = Boolean(r.validFrom || r.validUntil);
    const id = trip ? `t|${r.locationId}|${r.validFrom ?? ''}|${r.validUntil ?? ''}|${r.label ?? ''}` : `w|${r.locationId}`;
    let g = groups.get(id);
    if (!g) {
      g = { key: nextKey(), locationId: r.locationId, trip, validFrom: r.validFrom ?? '', validUntil: r.validUntil ?? '', label: r.label ?? '', rows: [] };
      groups.set(id, g);
    }
    g.rows.push({ key: nextKey(), day: r.day, start: hhmm(r.startTime), end: hhmm(r.endTime) });
  }
  for (const g of groups.values()) g.rows.sort((a, b) => DAYS.indexOf(a.day) - DAYS.indexOf(b.day) || a.start.localeCompare(b.start));
  return [...groups.values()];
}

function flatten(groups: Group[]): { rules: Rule[]; owners: string[] } {
  const rules: Rule[] = [];
  const owners: string[] = [];
  for (const g of groups) {
    for (const r of g.rows) {
      rules.push({
        locationId: g.locationId,
        day: r.day,
        startTime: `${r.start}:00`,
        endTime: `${r.end}:00`,
        validFrom: g.trip ? g.validFrom || undefined : undefined,
        validUntil: g.trip ? g.validUntil || undefined : undefined,
        label: g.trip ? g.label.trim() || undefined : undefined,
      });
      owners.push(r.key);
    }
  }
  return { rules, owners };
}

export function HoursSection() {
  const { t } = useT();
  const locations = useLocations();
  const rules = useQuery({ queryKey: keys.rules, queryFn: api.rules });
  if (locations.isPending || rules.isPending) return <Spinner />;
  if (locations.isError || rules.isError) return <Notice tone="danger">{errorMessage(locations.error ?? rules.error, t)}</Notice>;
  if (locations.data.length === 0) return <Notice>{t.settings.noLocations}</Notice>;
  return <HoursEditor key={rules.dataUpdatedAt} locations={locations.data} initial={rules.data} />;
}

function HoursEditor({ locations, initial }: { locations: Location[]; initial: Rule[] }) {
  const { t } = useT();
  const qc = useQueryClient();
  const [groups, setGroups] = useState<Group[]>(() => {
    const g = groupRules(initial);
    // Always show a weekly block for each active location so hours can be added.
    for (const l of locations.filter((x) => x.isActive)) {
      if (!g.some((x) => !x.trip && x.locationId === l.id)) g.push({ key: nextKey(), locationId: l.id, trip: false, validFrom: '', validUntil: '', label: '', rows: [] });
    }
    return g;
  });
  const [dirty, setDirty] = useState(false);
  const [rowErrors, setRowErrors] = useState<Record<string, string>>({});

  const update = (key: string, fn: (g: Group) => Group | null) => {
    setGroups((gs) => gs.flatMap((g) => (g.key === key ? (fn(g) ?? []) : [g])));
    setDirty(true);
  };
  const updateRow = (gKey: string, rKey: string, patch: Partial<Row>) =>
    update(gKey, (g) => ({ ...g, rows: g.rows.map((r) => (r.key === rKey ? { ...r, ...patch } : r)) }));
  const addRow = (gKey: string) =>
    update(gKey, (g) => {
      const last = g.rows[g.rows.length - 1];
      const nextDay: DayOfWeek = last ? (DAYS[(DAYS.indexOf(last.day) + 1) % 7] ?? 'Monday') : 'Monday';
      return { ...g, rows: [...g.rows, { key: nextKey(), day: nextDay, start: last?.start ?? '11:00', end: last?.end ?? '19:00' }] };
    });
  const addTrip = () => {
    const guest = locations.find((l) => l.isActive && !groups.some((g) => !g.trip && g.locationId === l.id && g.rows.length > 0)) ?? locations[0];
    if (!guest) return;
    setGroups((gs) => [
      ...gs,
      {
        key: nextKey(),
        locationId: guest.id,
        trip: true,
        validFrom: '',
        validUntil: '',
        label: '',
        rows: DAYS.map((day) => ({ key: nextKey(), day, start: '12:00', end: '20:00' })),
      },
    ]);
    setDirty(true);
  };

  const save = useMutation({
    mutationFn: () => api.replaceRules(flatten(groups).rules),
    onSuccess: (data) => {
      qc.setQueryData(keys.rules, data);
      void qc.invalidateQueries({ queryKey: ['public'] });
      setDirty(false);
      setRowErrors({});
      showToast({ title: t.common.saved, variant: 'success' });
    },
    onError: (error) => {
      if (!(error instanceof ApiError) || !error.problem.errors) return;
      const { owners } = flatten(groups);
      const map: Record<string, string> = {};
      for (const [field, msgs] of Object.entries(error.problem.errors)) {
        const m = /^rules\[(\d+)\]/i.exec(field);
        const owner = m ? owners[Number(m[1])] : undefined;
        if (owner && msgs[0]) map[owner] = msgs[0];
      }
      setRowErrors(map);
    },
  });

  const weekly = groups.filter((g) => !g.trip);
  const trips = groups.filter((g) => g.trip);
  const locName = (id: string) => locations.find((l) => l.id === id)?.name ?? '—';

  const rowsEditor = (g: Group) => (
    <div className="flex flex-col gap-3">
      {g.rows.map((r) => (
        <div key={r.key} className="border-b border-line pb-3 last:border-0 sm:border-0 sm:pb-0">
          <div className="grid grid-cols-[minmax(0,1fr)_minmax(0,1fr)_auto] items-end gap-2 sm:grid-cols-[minmax(0,1fr)_9.5rem_9.5rem_auto]">
            <Select
              label={t.settings.day}
              value={r.day}
              onChange={(e) => updateRow(g.key, r.key, { day: e.target.value as DayOfWeek })}
              wrapperClassName="col-span-3 sm:col-span-1"
            >
              {DAYS.map((d) => (
                <option key={d} value={d}>
                  {t.enums.days[d]}
                </option>
              ))}
            </Select>
            <Input type="time" label={t.settings.from} value={r.start} onChange={(e) => updateRow(g.key, r.key, { start: e.target.value })} required />
            <Input type="time" label={t.settings.to} value={r.end} onChange={(e) => updateRow(g.key, r.key, { end: e.target.value })} required />
            <Button
              variant="ghost"
              size="icon"
              aria-label={t.settings.removeRow}
              onClick={() => update(g.key, (x) => ({ ...x, rows: x.rows.filter((y) => y.key !== r.key) }))}
            >
              <Trash2 className="h-4 w-4" aria-hidden />
            </Button>
          </div>
          {(rowErrors[r.key] || (r.start && r.end && r.end <= r.start)) && (
            <p className="mt-1 text-xs font-medium text-danger">{rowErrors[r.key] ?? t.errors.endAfterStart}</p>
          )}
        </div>
      ))}
      <div>
        <Button size="sm" variant="ghost" onClick={() => addRow(g.key)}>
          <Plus className="h-4 w-4" aria-hidden />
          {t.settings.addDay}
        </Button>
      </div>
    </div>
  );

  const invalid = groups.some((g) => g.rows.some((r) => !r.start || !r.end || r.end <= r.start) || (g.trip && (!g.validFrom || !g.validUntil || g.validUntil < g.validFrom)));

  return (
    <div className="flex flex-col gap-5 pb-20">
      <section>
        <SectionTitle>{t.settings.weekly}</SectionTitle>
        <p className="mb-3 text-sm text-muted">{t.settings.weeklyHint}</p>
        <div className="flex flex-col gap-3">
          {weekly.map((g) => (
            <Card key={g.key}>
              <p className="mb-2 font-semibold">{locName(g.locationId)}</p>
              {rowsEditor(g)}
            </Card>
          ))}
        </div>
      </section>

      <section>
        <SectionTitle
          actions={
            <Button size="sm" variant="outline" onClick={addTrip}>
              <Plane className="h-4 w-4" aria-hidden />
              {t.settings.addTrip}
            </Button>
          }
        >
          {t.settings.trips}
        </SectionTitle>
        <p className="mb-3 text-sm text-muted">{t.settings.tripsHint}</p>
        <div className="flex flex-col gap-3">
          {trips.map((g) => (
            <Card key={g.key}>
              <div className="mb-3 grid gap-3 sm:grid-cols-2">
                <Select label={t.project.location} value={g.locationId} onChange={(e) => update(g.key, (x) => ({ ...x, locationId: e.target.value }))}>
                  {locations
                    .filter((l) => l.isActive || l.id === g.locationId)
                    .map((l) => (
                      <option key={l.id} value={l.id}>
                        {l.name}
                        {l.city ? ` · ${l.city}` : ''}
                      </option>
                    ))}
                </Select>
                <Input
                  label={t.settings.tripLabel}
                  placeholder={t.settings.tripLabelHint}
                  value={g.label}
                  maxLength={80}
                  onChange={(e) => update(g.key, (x) => ({ ...x, label: e.target.value }))}
                />
                <Input type="date" label={t.settings.validFrom} value={g.validFrom} required onChange={(e) => update(g.key, (x) => ({ ...x, validFrom: e.target.value }))} />
                <Input
                  type="date"
                  label={t.settings.validUntil}
                  value={g.validUntil}
                  min={g.validFrom || undefined}
                  required
                  onChange={(e) => update(g.key, (x) => ({ ...x, validUntil: e.target.value }))}
                  error={g.validFrom && g.validUntil && g.validUntil < g.validFrom ? t.errors.endAfterStart : undefined}
                />
              </div>
              {rowsEditor(g)}
              <div className="mt-2 flex justify-end border-t border-line pt-2">
                <Button size="sm" variant="ghost" className="text-danger" onClick={() => update(g.key, () => null)}>
                  <Trash2 className="h-4 w-4" aria-hidden />
                  {t.common.delete}
                </Button>
              </div>
            </Card>
          ))}
        </div>
      </section>

      {save.error && <Notice tone="danger">{errorMessage(save.error, t)}</Notice>}
      <div className="sticky bottom-20 z-10 flex justify-end lg:bottom-4">
        <Button size="lg" loading={save.isPending} disabled={!dirty || invalid} onClick={() => save.mutate()} className="shadow-lg">
          {t.settings.saveHours}
        </Button>
      </div>
    </div>
  );
}
