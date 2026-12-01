import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Pencil, Plus, Scissors, Trash2 } from 'lucide-react';
import { useState } from 'react';
import { Badge, Button, Card, EmptyState, Input, Notice, Select, Spinner, Switch, Textarea } from '@/components/ui/primitives';
import { api } from '@/lib/api/api';
import type { ArtistProfile, BookingMode, DepositKind, Service, ServiceKind } from '@/lib/api/types';
import { formatDuration, formatMoney, minorToInput, parseMoney } from '@/lib/format';
import { errorMessage, fieldError } from '@/lib/i18n/errors';
import { useT } from '@/lib/i18n/I18nProvider';
import { showToast } from '@/lib/toast';
import { keys, useServices } from '../hooks';

export function ServicesSection({ profile }: { profile: ArtistProfile }) {
  const { t, locale } = useT();
  const qc = useQueryClient();
  const services = useServices();
  const [editing, setEditing] = useState<string | 'new' | null>(null);
  const remove = useMutation({
    mutationFn: (id: string) => api.deleteService(id),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: keys.services });
      showToast({ title: t.common.deleted, variant: 'success' });
    },
    onError: (e) => showToast({ title: errorMessage(e, t), variant: 'error' }),
  });

  if (services.isPending) return <Spinner />;
  if (services.isError) return <Notice tone="danger">{errorMessage(services.error, t)}</Notice>;

  return (
    <div className="flex flex-col gap-4">
      <div className="flex justify-end">
        {editing !== 'new' && (
          <Button size="sm" onClick={() => setEditing('new')}>
            <Plus className="h-4 w-4" aria-hidden />
            {t.settings.addService}
          </Button>
        )}
      </div>
      {editing === 'new' && (
        <Card>
          <ServiceForm profile={profile} sortOrder={services.data.length} onDone={() => setEditing(null)} />
        </Card>
      )}
      {services.data.length === 0 && editing !== 'new' ? (
        <EmptyState icon={<Scissors className="h-8 w-8" />} title={t.settings.addService} />
      ) : (
        <ul className="flex flex-col gap-3">
          {services.data.map((s) => (
            <Card as="li" key={s.id}>
              {editing === s.id ? (
                <ServiceForm profile={profile} service={s} sortOrder={s.sortOrder} onDone={() => setEditing(null)} />
              ) : (
                <div className="flex items-start justify-between gap-3">
                  <div className="min-w-0">
                    <p className="flex flex-wrap items-center gap-2 font-semibold">
                      {s.title}
                      {!s.active && <Badge>{t.settings.inactive}</Badge>}
                    </p>
                    <p className="text-sm text-muted">
                      {t.enums.serviceKind[s.kind]} · {formatDuration(s.durationMinutes)} · {t.enums.bookingMode[s.bookingMode]}
                    </p>
                    <p className="text-xs text-muted">
                      {s.priceMinor != null ? formatMoney(s.priceMinor, profile.currency, locale) : t.settings.priceOnRequest}
                      {s.depositKind !== 'None' &&
                        ` · ${t.portal.deposit}: ${s.depositKind === 'Percent' ? `${s.depositValue}%` : formatMoney(s.depositValue, profile.currency, locale)}`}
                    </p>
                  </div>
                  <div className="flex shrink-0 items-center">
                    <Button variant="ghost" size="icon" aria-label={t.common.edit} onClick={() => setEditing(s.id)}>
                      <Pencil className="h-4 w-4" aria-hidden />
                    </Button>
                    <Button
                      variant="ghost"
                      size="icon"
                      aria-label={t.common.delete}
                      loading={remove.isPending && remove.variables === s.id}
                      onClick={() => remove.mutate(s.id)}
                    >
                      {!(remove.isPending && remove.variables === s.id) && <Trash2 className="h-4 w-4" aria-hidden />}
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

function ServiceForm({ profile, service, sortOrder, onDone }: { profile: ArtistProfile; service?: Service; sortOrder: number; onDone: () => void }) {
  const { t } = useT();
  const qc = useQueryClient();
  const cur = profile.currency;
  const [form, setForm] = useState({
    kind: service?.kind ?? ('TattooSession' as ServiceKind),
    title: service?.title ?? '',
    description: service?.description ?? '',
    durationMinutes: String(service?.durationMinutes ?? 120),
    bufferBeforeMinutes: String(service?.bufferBeforeMinutes ?? 0),
    bufferAfterMinutes: String(service?.bufferAfterMinutes ?? 15),
    minLeadMinutes: String(service?.minLeadMinutes ?? 24 * 60),
    maxHorizonDays: String(service?.maxHorizonDays ?? 90),
    bookingMode: service?.bookingMode ?? ('ApprovalRequired' as BookingMode),
    depositKind: service?.depositKind ?? ('None' as DepositKind),
    depositValue: service ? (service.depositKind === 'Fixed' ? minorToInput(service.depositValue, cur) : String(service.depositValue || '')) : '',
    price: service?.priceMinor != null ? minorToInput(service.priceMinor, cur) : '',
    active: service?.active ?? true,
  });
  const set = <K extends keyof typeof form>(k: K, v: (typeof form)[K]) => setForm((f) => ({ ...f, [k]: v }));
  const instantWithDeposit = form.bookingMode === 'Instant' && form.depositKind !== 'None';
  const priceMinor = form.price.trim() ? parseMoney(form.price, cur) : undefined;
  const depositValue = form.depositKind === 'Fixed' ? (parseMoney(form.depositValue, cur) ?? 0) : form.depositKind === 'Percent' ? Number(form.depositValue) || 0 : 0;

  const save = useMutation({
    mutationFn: () =>
      api.saveService(service?.id ?? null, {
        kind: form.kind,
        title: form.title.trim(),
        description: form.description.trim() || undefined,
        durationMinutes: Number(form.durationMinutes),
        bufferBeforeMinutes: Number(form.bufferBeforeMinutes),
        bufferAfterMinutes: Number(form.bufferAfterMinutes),
        minLeadMinutes: Number(form.minLeadMinutes),
        maxHorizonDays: Number(form.maxHorizonDays),
        bookingMode: form.bookingMode,
        depositKind: form.depositKind,
        depositValue,
        priceMinor: priceMinor ?? undefined,
        active: form.active,
        sortOrder,
      }),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: keys.services });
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
      <Select label={t.settings.kind} value={form.kind} onChange={(e) => set('kind', e.target.value as ServiceKind)}>
        {(['TattooSession', 'Consultation'] as ServiceKind[]).map((k) => (
          <option key={k} value={k}>
            {t.enums.serviceKind[k]}
          </option>
        ))}
      </Select>
      <Input label={t.settings.titleField} value={form.title} onChange={(e) => set('title', e.target.value)} error={err('title')} required maxLength={80} />
      <Textarea label={t.settings.description} value={form.description} onChange={(e) => set('description', e.target.value)} error={err('description')} rows={2} wrapperClassName="sm:col-span-2" />
      <Input type="number" min={15} max={840} step={15} label={t.settings.duration} value={form.durationMinutes} onChange={(e) => set('durationMinutes', e.target.value)} error={err('durationMinutes')} />
      <Select label={t.settings.bookingMode} value={form.bookingMode} onChange={(e) => set('bookingMode', e.target.value as BookingMode)} error={err('bookingMode')}>
        {(['ApprovalRequired', 'Instant', 'RequestOnly'] as BookingMode[]).map((m) => (
          <option key={m} value={m}>
            {t.enums.bookingMode[m]}
          </option>
        ))}
      </Select>
      <Input type="number" min={0} max={240} label={t.settings.bufferBefore} value={form.bufferBeforeMinutes} onChange={(e) => set('bufferBeforeMinutes', e.target.value)} error={err('bufferBeforeMinutes')} />
      <Input type="number" min={0} max={240} label={t.settings.bufferAfter} value={form.bufferAfterMinutes} onChange={(e) => set('bufferAfterMinutes', e.target.value)} error={err('bufferAfterMinutes')} />
      <Input type="number" min={0} max={86400} label={t.settings.leadTime} value={form.minLeadMinutes} onChange={(e) => set('minLeadMinutes', e.target.value)} error={err('minLeadMinutes')} />
      <Input type="number" min={1} max={365} label={t.settings.horizon} value={form.maxHorizonDays} onChange={(e) => set('maxHorizonDays', e.target.value)} error={err('maxHorizonDays')} />
      <Input
        label={`${t.settings.price} (${cur})`}
        inputMode="decimal"
        hint={t.settings.priceHint}
        value={form.price}
        onChange={(e) => set('price', e.target.value)}
        error={err('priceMinor') ?? (form.price.trim() && priceMinor == null ? t.errors.fixFields : undefined)}
      />
      <div className="grid grid-cols-2 gap-3">
        <Select label={t.settings.depositKind} value={form.depositKind} onChange={(e) => set('depositKind', e.target.value as DepositKind)} error={err('depositKind')}>
          {(['None', 'Percent', 'Fixed'] as DepositKind[]).map((k) => (
            <option key={k} value={k}>
              {t.enums.depositKind[k]}
            </option>
          ))}
        </Select>
        {form.depositKind !== 'None' && (
          <Input
            label={form.depositKind === 'Percent' ? '%' : cur}
            inputMode="decimal"
            value={form.depositValue}
            onChange={(e) => set('depositValue', e.target.value)}
            error={err('depositValue')}
          />
        )}
      </div>
      {instantWithDeposit && (
        <Notice tone="warning" className="sm:col-span-2">
          {t.settings.instantNoDeposit}
        </Notice>
      )}
      <Switch label={t.settings.active} checked={form.active} onChange={(v) => set('active', v)} />
      {save.error && (
        <Notice tone="danger" className="sm:col-span-2">
          {errorMessage(save.error, t)}
        </Notice>
      )}
      <div className="flex justify-end gap-2 sm:col-span-2">
        <Button variant="ghost" onClick={onDone}>
          {t.common.cancel}
        </Button>
        <Button type="submit" loading={save.isPending} disabled={instantWithDeposit}>
          {t.common.save}
        </Button>
      </div>
    </form>
  );
}
