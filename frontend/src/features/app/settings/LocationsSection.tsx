import { useMutation, useQueryClient } from '@tanstack/react-query';
import { MapPin, Pencil, Plus, Trash2 } from 'lucide-react';
import { useState } from 'react';
import { Badge, Button, Card, EmptyState, Input, Notice, Select, Spinner, Switch } from '@/components/ui/primitives';
import { api } from '@/lib/api/api';
import type { ArtistProfile, Location } from '@/lib/api/types';
import { errorMessage, fieldError } from '@/lib/i18n/errors';
import { useT } from '@/lib/i18n/I18nProvider';
import { timeZoneOptions } from '@/lib/timezones';
import { showToast } from '@/lib/toast';
import { keys, useLocations } from '../hooks';

export function LocationsSection({ profile }: { profile: ArtistProfile }) {
  const { t } = useT();
  const qc = useQueryClient();
  const locations = useLocations();
  const [editing, setEditing] = useState<string | 'new' | null>(null);
  const refresh = () => {
    void qc.invalidateQueries({ queryKey: keys.locations });
    void qc.invalidateQueries({ queryKey: keys.rules });
  };
  const toggle = useMutation({
    mutationFn: (l: Location) => api.saveLocation(l.id, { name: l.name, address: l.address, city: l.city, country: l.country, timeZone: l.timeZone, isActive: !l.isActive }),
    onSuccess: refresh,
    onError: (e) => showToast({ title: errorMessage(e, t), variant: 'error' }),
  });
  const remove = useMutation({
    mutationFn: (id: string) => api.deleteLocation(id),
    onSuccess: () => {
      refresh();
      showToast({ title: t.common.deleted, variant: 'success' });
    },
    onError: (e) => showToast({ title: errorMessage(e, t), variant: 'error' }),
  });

  if (locations.isPending) return <Spinner />;
  if (locations.isError) return <Notice tone="danger">{errorMessage(locations.error, t)}</Notice>;

  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <p className="text-sm text-muted">{t.settings.locationsHint}</p>
        {editing !== 'new' && (
          <Button size="sm" onClick={() => setEditing('new')}>
            <Plus className="h-4 w-4" aria-hidden />
            {t.settings.addLocation}
          </Button>
        )}
      </div>
      {editing === 'new' && (
        <Card>
          <LocationForm profile={profile} onDone={() => setEditing(null)} />
        </Card>
      )}
      {locations.data.length === 0 && editing !== 'new' ? (
        <EmptyState icon={<MapPin className="h-8 w-8" />} title={t.settings.noLocations} />
      ) : (
        <ul className="flex flex-col gap-3">
          {locations.data.map((l) => (
            <Card as="li" key={l.id}>
              {editing === l.id ? (
                <LocationForm profile={profile} location={l} onDone={() => setEditing(null)} />
              ) : (
                <div className="flex flex-wrap items-center justify-between gap-3">
                  <div className="min-w-0">
                    <p className="flex items-center gap-2 font-semibold">
                      {l.name}
                      {!l.isActive && <Badge>{t.settings.inactive}</Badge>}
                    </p>
                    <p className="text-sm text-muted">{[l.address, l.city, l.country].filter(Boolean).join(' · ')}</p>
                    <p className="text-xs text-muted">{l.timeZone.replace(/_/g, ' ')}</p>
                  </div>
                  <div className="flex items-center gap-1">
                    <Switch label={<span className="sr-only">{t.settings.active}</span>} checked={l.isActive} disabled={toggle.isPending} onChange={() => toggle.mutate(l)} />
                    <Button variant="ghost" size="icon" aria-label={t.common.edit} onClick={() => setEditing(l.id)}>
                      <Pencil className="h-4 w-4" aria-hidden />
                    </Button>
                    <Button
                      variant="ghost"
                      size="icon"
                      aria-label={t.common.delete}
                      loading={remove.isPending && remove.variables === l.id}
                      onClick={() => remove.mutate(l.id)}
                    >
                      {!(remove.isPending && remove.variables === l.id) && <Trash2 className="h-4 w-4" aria-hidden />}
                    </Button>
                  </div>
                </div>
              )}
            </Card>
          ))}
        </ul>
      )}
    </div>
  );
}

function LocationForm({ profile, location, onDone }: { profile: ArtistProfile; location?: Location; onDone: () => void }) {
  const { t } = useT();
  const qc = useQueryClient();
  const [form, setForm] = useState({
    name: location?.name ?? '',
    address: location?.address ?? '',
    city: location?.city ?? '',
    country: location?.country ?? profile.country,
    timeZone: location?.timeZone ?? profile.timeZone,
    isActive: location?.isActive ?? true,
  });
  const save = useMutation({
    mutationFn: () =>
      api.saveLocation(location?.id ?? null, {
        name: form.name.trim(),
        address: form.address.trim() || undefined,
        city: form.city.trim() || undefined,
        country: form.country,
        timeZone: form.timeZone,
        isActive: form.isActive,
      }),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: keys.locations });
      showToast({ title: t.common.saved, variant: 'success' });
      onDone();
    },
  });
  const err = (f: string) => fieldError(save.error, f);
  return (
    <form
      className="grid gap-3 sm:grid-cols-2"
      onSubmit={(e) => {
        e.preventDefault();
        save.mutate();
      }}
    >
      <Input label={t.settings.name} value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} error={err('name')} required maxLength={80} />
      <Input label={t.settings.city} value={form.city} onChange={(e) => setForm({ ...form, city: e.target.value })} error={err('city')} />
      <Input label={t.settings.address} value={form.address} onChange={(e) => setForm({ ...form, address: e.target.value })} error={err('address')} wrapperClassName="sm:col-span-2" />
      <Select label={t.settings.country} value={form.country} onChange={(e) => setForm({ ...form, country: e.target.value })} error={err('country')}>
        <option value="US">{t.onboarding.us}</option>
        <option value="MX">{t.onboarding.mx}</option>
      </Select>
      <Select label={t.settings.timeZone} value={form.timeZone} onChange={(e) => setForm({ ...form, timeZone: e.target.value })} error={err('timeZone')}>
        {timeZoneOptions(form.timeZone).map((tz) => (
          <option key={tz} value={tz}>
            {tz.replace(/_/g, ' ')}
          </option>
        ))}
      </Select>
      <Switch label={t.settings.active} checked={form.isActive} onChange={(v) => setForm({ ...form, isActive: v })} />
      {save.error && !err('name') && (
        <Notice tone="danger" className="sm:col-span-2">
          {errorMessage(save.error, t)}
        </Notice>
      )}
      <div className="flex justify-end gap-2 sm:col-span-2">
        <Button variant="ghost" onClick={onDone}>
          {t.common.cancel}
        </Button>
        <Button type="submit" loading={save.isPending}>
          {t.common.save}
        </Button>
      </div>
    </form>
  );
}
