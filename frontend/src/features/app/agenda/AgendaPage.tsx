import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  AlertTriangle,
  CalendarOff,
  CalendarPlus,
  CalendarSync,
  Check,
  ChevronLeft,
  ChevronRight,
  Clock,
  Hourglass,
  Lock,
  Repeat,
  Share2,
  Trash2,
  UserX,
  X,
} from 'lucide-react';
import { useMemo, useState } from 'react';
import { Link, useSearchParams } from 'react-router';
import { AppointmentBadge } from '@/components/StatusBadge';
import { Menu } from '@/components/ui/Menu';
import { Button, ButtonLink, Card, EmptyState, Notice, PageHeader, Segmented, Spinner } from '@/components/ui/primitives';
import { api } from '@/lib/api/api';
import type { Appointment, Block, Location, Service } from '@/lib/api/types';
import { addDays, isDateOnly, localDate, startOfWeek, todayIn, zonedToUtc } from '@/lib/datetime';
import { formatDateOnly, formatRelative, formatTime } from '@/lib/format';
import { errorMessage } from '@/lib/i18n/errors';
import { useT } from '@/lib/i18n/I18nProvider';
import { showToast } from '@/lib/toast';
import { useNow } from '@/lib/useNow';
import { cn } from '@/lib/cn';
import { keys, useLocations, useProfile, useServices } from '../hooks';
import { BlockDialog, CancelDialog, NewAppointmentDialog, RescheduleDialog } from './AgendaDialogs';
import { OpeningsPanel, shareOpening } from './Openings';

type View = 'day' | 'week';

type Item =
  | { kind: 'appointment'; at: number; appointment: Appointment }
  | { kind: 'block'; at: number; block: Block; allDay: boolean };

export default function AgendaPage() {
  const profile = useProfile();
  const locations = useLocations();
  const services = useServices();
  const { t } = useT();
  if (profile.isPending || locations.isPending || services.isPending) return <Spinner />;
  const error = profile.error ?? locations.error ?? services.error;
  if (error || !profile.data || !locations.data || !services.data) return <Notice tone="danger">{errorMessage(error, t)}</Notice>;
  return (
    <Agenda
      timeZone={profile.data.timeZone}
      slug={profile.data.slug}
      artistName={profile.data.displayName}
      locations={locations.data}
      services={services.data}
    />
  );
}

function Agenda({
  timeZone,
  slug,
  artistName,
  locations,
  services,
}: {
  timeZone: string;
  slug: string;
  artistName: string;
  locations: Location[];
  services: Service[];
}) {
  const { t, locale } = useT();
  const [params, setParams] = useSearchParams();
  const today = todayIn(timeZone);
  const date = isDateOnly(params.get('date')) ? params.get('date')! : today;
  const view: View = params.get('view') === 'week' ? 'week' : 'day';
  const rangeStart = view === 'week' ? startOfWeek(date) : date;
  const rangeDays = view === 'week' ? 7 : 1;
  const from = zonedToUtc(rangeStart, '00:00', timeZone).toISOString();
  const to = zonedToUtc(addDays(rangeStart, rangeDays), '00:00', timeZone).toISOString();
  const agenda = useQuery({ queryKey: keys.agenda(from, to), queryFn: () => api.agenda(from, to) });

  const [dialog, setDialog] = useState<null | 'block' | 'new'>(null);
  const [rescheduling, setRescheduling] = useState<Appointment | null>(null);
  const [cancelling, setCancelling] = useState<Appointment | null>(null);
  const [openings, setOpenings] = useState<{ date: string; serviceId?: string; n: number } | null>(null);
  const locationsById = useMemo(() => new Map(locations.map((l) => [l.id, l])), [locations]);

  const navigate = (next: { date?: string; view?: View }) => {
    const p = new URLSearchParams(params);
    p.set('date', next.date ?? date);
    const v = next.view ?? view;
    if (v === 'week') p.set('view', 'week');
    else p.delete('view');
    setParams(p, { replace: true });
  };
  const step = (dir: number) => navigate({ date: addDays(date, dir * rangeDays) });

  const days = useMemo(() => {
    const map = new Map<string, Item[]>();
    const list = Array.from({ length: rangeDays }, (_, i) => addDays(rangeStart, i));
    for (const d of list) map.set(d, []);
    if (agenda.data) {
      for (const a of agenda.data.appointments) {
        map.get(localDate(a.startsAt, a.timeZone))?.push({ kind: 'appointment', at: Date.parse(a.startsAt), appointment: a });
      }
      for (const b of agenda.data.blocks) {
        const first = localDate(b.startsAt, timeZone);
        const last = localDate(new Date(Date.parse(b.endsAt) - 1), timeZone);
        for (const d of list) {
          if (d < first || d > last) continue;
          const allDay = b.allDay || first !== last;
          map.get(d)?.push({ kind: 'block', at: allDay ? 0 : Date.parse(b.startsAt), block: b, allDay });
        }
      }
    }
    for (const items of map.values()) items.sort((a, b) => a.at - b.at);
    return list.map((d) => ({ date: d, items: map.get(d) ?? [] }));
  }, [agenda.data, rangeDays, rangeStart, timeZone]);
  const conflicts = new Set(agenda.data?.conflictingAppointmentIds ?? []);

  const onCancelled = (a: Appointment) => {
    const freedDate = localDate(a.startsAt, a.timeZone);
    showToast({
      title: t.agenda.cancelledShare,
      variant: 'success',
      duration: 12000,
      actions: [
        a.serviceId && services.some((s) => s.id === a.serviceId && s.bookingMode !== 'RequestOnly')
          ? {
              label: t.agenda.shareOpening,
              onClick: () => void shareOpening({ slug, artistName, serviceId: a.serviceId!, slot: a, t, locale }),
            }
          : {
              label: t.agenda.openings,
              onClick: () => setOpenings({ date: freedDate, n: Date.now() }),
            },
      ],
    });
    setOpenings({ date: freedDate, serviceId: a.serviceId, n: Date.now() });
  };

  const hasSetup = locations.some((l) => l.isActive) && services.some((s) => s.active);
  const title =
    view === 'week'
      ? t.agenda.weekOf(formatDateOnly(rangeStart, locale, { month: 'short', day: 'numeric' }))
      : formatDateOnly(date, locale, { weekday: 'long', month: 'long', day: 'numeric' });

  return (
    <div>
      <PageHeader
        title={t.agenda.title}
        actions={
          <>
            <Button variant="outline" onClick={() => setDialog('block')}>
              <CalendarOff className="h-4 w-4" aria-hidden />
              {t.agenda.blockDates}
            </Button>
            <Button onClick={() => setDialog('new')} disabled={!locations.some((l) => l.isActive)}>
              <CalendarPlus className="h-4 w-4" aria-hidden />
              {t.agenda.newAppointment}
            </Button>
          </>
        }
      />

      {!hasSetup && (
        <Notice className="mb-4">
          <p>{t.agenda.setupHint}</p>
          <ButtonLink to="/app/settings" variant="outline" size="sm" className="mt-2">
            {t.agenda.goSettings}
          </ButtonLink>
        </Notice>
      )}

      <div className="mb-4 flex flex-wrap items-center gap-2">
        <div className="flex min-w-0 basis-full items-center sm:flex-1 sm:basis-auto">
          <Button variant="ghost" size="icon" onClick={() => step(-1)} aria-label={t.agenda.prev}>
            <ChevronLeft className="h-5 w-5" aria-hidden />
          </Button>
          <Button variant="ghost" size="icon" onClick={() => step(1)} aria-label={t.agenda.next}>
            <ChevronRight className="h-5 w-5" aria-hidden />
          </Button>
          <h2 className="ml-1 min-w-0 flex-1 truncate text-lg font-semibold capitalize">{title}</h2>
        </div>
        <input
          type="date"
          value={date}
          onChange={(e) => isDateOnly(e.target.value) && navigate({ date: e.target.value })}
          className="min-h-11 rounded-xl border border-line bg-surface px-3 text-sm"
          aria-label={t.agenda.date}
        />
        {date !== today && (
          <Button variant="outline" size="sm" onClick={() => navigate({ date: today })}>
            {t.common.today}
          </Button>
        )}
        <Segmented
          label={t.agenda.title}
          value={view}
          onChange={(v) => navigate({ view: v })}
          options={[
            { value: 'day', label: t.agenda.day },
            { value: 'week', label: t.agenda.week },
          ]}
        />
      </div>

      {agenda.isError && (
        <Notice tone="danger" className="mb-4">
          {errorMessage(agenda.error, t)}
        </Notice>
      )}

      <div className="grid gap-6 lg:grid-cols-[1fr_320px]">
        <div className="flex flex-col gap-5">
          {agenda.isPending ? (
            <Spinner />
          ) : (
            days.map(({ date: d, items }) => (
              <section key={d} aria-labelledby={`day-${d}`}>
                {view === 'week' && (
                  <div className="mb-2 flex items-center justify-between">
                    <h3 id={`day-${d}`} className={cn('text-sm font-semibold capitalize', d === today && 'text-accent')}>
                      {formatDateOnly(d, locale, { weekday: 'long', month: 'short', day: 'numeric' })}
                    </h3>
                    <button
                      type="button"
                      className="min-h-9 rounded-lg px-2 text-xs font-medium text-muted hover:bg-surface-2 hover:text-fg"
                      onClick={() => setOpenings({ date: d, n: Date.now() })}
                    >
                      <Share2 className="mr-1 inline h-3.5 w-3.5" aria-hidden />
                      {t.agenda.openings}
                    </button>
                  </div>
                )}
                {view === 'day' && <h3 id={`day-${d}`} className="sr-only">{title}</h3>}
                {items.length === 0 ? (
                  view === 'day' ? (
                    <EmptyState icon={<Clock className="h-8 w-8" />} title={t.agenda.empty} />
                  ) : (
                    <p className="rounded-xl border border-dashed border-line px-4 py-3 text-sm text-muted">{t.agenda.empty}</p>
                  )
                ) : (
                  <ul className="flex flex-col gap-2">
                    {items.map((item) =>
                      item.kind === 'appointment' ? (
                        <AppointmentRow
                          key={item.appointment.id}
                          appointment={item.appointment}
                          location={locationsById.get(item.appointment.locationId)}
                          conflict={conflicts.has(item.appointment.id)}
                          onReschedule={() => setRescheduling(item.appointment)}
                          onCancel={() => setCancelling(item.appointment)}
                        />
                      ) : (
                        <BlockRow key={`${item.block.id}-${d}`} block={item.block} allDay={item.allDay} timeZone={timeZone} />
                      ),
                    )}
                  </ul>
                )}
              </section>
            ))
          )}
        </div>
        <div>
          <OpeningsPanel
            key={openings ? `${openings.date}-${openings.n}` : date}
            date={openings?.date ?? date}
            services={services}
            slug={slug}
            artistName={artistName}
            initialServiceId={openings?.serviceId}
          />
        </div>
      </div>

      {dialog === 'block' && <BlockDialog open onOpenChange={(o) => !o && setDialog(null)} date={date < today ? today : date} timeZone={timeZone} />}
      {dialog === 'new' && (
        <NewAppointmentDialog open onOpenChange={(o) => !o && setDialog(null)} date={date} locations={locations} services={services.filter((s) => s.active)} />
      )}
      {rescheduling && <RescheduleDialog appointment={rescheduling} locations={locations} onClose={() => setRescheduling(null)} />}
      {cancelling && <CancelDialog appointment={cancelling} onClose={() => setCancelling(null)} onCancelled={onCancelled} />}
    </div>
  );
}

function AppointmentRow({
  appointment: a,
  location,
  conflict,
  onReschedule,
  onCancel,
}: {
  appointment: Appointment;
  location?: Location;
  conflict: boolean;
  onReschedule: () => void;
  onCancel: () => void;
}) {
  const { t, locale } = useT();
  const qc = useQueryClient();
  const now = useNow();
  const act = useMutation({
    mutationFn: (action: 'confirm' | 'complete' | 'noShow') =>
      action === 'confirm' ? api.confirmAppointment(a.id) : action === 'complete' ? api.completeAppointment(a.id) : api.noShowAppointment(a.id),
    onSuccess: () => {
      showToast({ title: t.agenda.updated, variant: 'success' });
      void qc.invalidateQueries({ queryKey: keys.agendaAll });
    },
    onError: (error) => showToast({ title: errorMessage(error, t), variant: 'error' }),
  });
  const active = a.status === 'Pending' || a.status === 'Confirmed';
  const started = Date.parse(a.startsAt) <= now;
  const dimmed = a.status === 'Cancelled' || a.status === 'Expired';

  return (
    <Card as="li" className={cn('flex items-start gap-3 p-3 sm:p-4', dimmed && 'opacity-60', conflict && 'border-warning')}>
      <div className="w-16 shrink-0 pt-0.5 text-right">
        <p className="text-sm font-bold">{formatTime(a.startsAt, a.timeZone, locale)}</p>
        <p className="text-xs text-muted">{formatTime(a.endsAt, a.timeZone, locale)}</p>
      </div>
      <div className={cn('w-1 self-stretch rounded-full', a.status === 'Pending' ? 'bg-warning' : a.status === 'Confirmed' ? 'bg-accent' : 'bg-line')} aria-hidden />
      <div className="min-w-0 flex-1">
        <div className="flex flex-wrap items-center gap-2">
          <p className={cn('truncate font-semibold', dimmed && 'line-through')}>{a.clientName ?? a.serviceTitle ?? '—'}</p>
          <AppointmentBadge status={a.status} />
        </div>
        <p className="truncate text-sm text-muted">
          {[a.serviceTitle, location?.city || location?.name].filter(Boolean).join(' · ')}
        </p>
        {a.status === 'Pending' && a.holdExpiresAt && (
          <p className="mt-1 flex items-center gap-1 text-xs font-medium text-warning">
            <Hourglass className="h-3.5 w-3.5" aria-hidden />
            {t.agenda.holdExpires(formatRelative(a.holdExpiresAt, locale, now))}
          </p>
        )}
        {conflict && (
          <p className="mt-1 flex items-center gap-1 text-xs font-medium text-warning">
            <AlertTriangle className="h-3.5 w-3.5" aria-hidden />
            {t.agenda.conflict}
          </p>
        )}
        {a.notes && <p className="mt-1 line-clamp-2 text-xs text-muted">{a.notes}</p>}
        {a.projectId && (
          <Link to={`/app/projects/${a.projectId}`} className="mt-1 inline-block text-xs font-medium text-accent hover:underline">
            {t.agenda.project} →
          </Link>
        )}
        {a.status === 'Pending' && (
          <div className="mt-2 flex gap-2">
            <Button size="sm" loading={act.isPending && act.variables === 'confirm'} onClick={() => act.mutate('confirm')}>
              <Check className="h-4 w-4" aria-hidden />
              {t.agenda.confirm}
            </Button>
            <Button size="sm" variant="outline" onClick={onCancel}>
              {t.agenda.cancel}
            </Button>
          </div>
        )}
      </div>
      <Menu
        label={t.agenda.actions}
        items={[
          { label: t.agenda.confirm, icon: <Check className="h-4 w-4" />, onSelect: () => act.mutate('confirm'), hidden: a.status !== 'Pending' },
          { label: t.agenda.reschedule, icon: <Repeat className="h-4 w-4" />, onSelect: onReschedule, hidden: !active },
          { label: t.agenda.complete, icon: <Check className="h-4 w-4" />, onSelect: () => act.mutate('complete'), hidden: a.status !== 'Confirmed' || !started },
          { label: t.agenda.noShow, icon: <UserX className="h-4 w-4" />, onSelect: () => act.mutate('noShow'), hidden: a.status !== 'Confirmed' || !started },
          { label: t.agenda.cancel, icon: <X className="h-4 w-4" />, onSelect: onCancel, hidden: !active, danger: true },
        ]}
      />
    </Card>
  );
}

function BlockRow({ block, allDay, timeZone }: { block: Block; allDay: boolean; timeZone: string }) {
  const { t, locale } = useT();
  const qc = useQueryClient();
  const remove = useMutation({
    mutationFn: () => api.deleteBlock(block.id),
    onSuccess: () => {
      showToast({ title: t.common.deleted, variant: 'success' });
      void qc.invalidateQueries({ queryKey: keys.agendaAll });
    },
    onError: (error) => showToast({ title: errorMessage(error, t), variant: 'error' }),
  });
  const ical = block.source === 'Ical';
  return (
    <li className="flex items-center gap-3 rounded-card border border-dashed border-line bg-surface-2/60 p-3 sm:px-4">
      <div className="w-16 shrink-0 text-right text-xs font-semibold text-muted">
        {allDay ? (
          t.agenda.allDay
        ) : (
          <>
            {formatTime(block.startsAt, timeZone, locale)}
            <br />
            {formatTime(block.endsAt, timeZone, locale)}
          </>
        )}
      </div>
      {ical ? <CalendarSync className="h-4 w-4 shrink-0 text-muted" aria-hidden /> : <Lock className="h-4 w-4 shrink-0 text-muted" aria-hidden />}
      <div className="min-w-0 flex-1">
        <p className="truncate text-sm font-medium">{block.title || (ical ? t.agenda.imported : t.agenda.blocked)}</p>
        <p className="text-xs text-muted">
          {ical ? t.agenda.imported : t.agenda.blocked}
          {allDay && block.allDay && ` · ${formatDateOnly(localDate(block.startsAt, timeZone), locale, { month: 'short', day: 'numeric' })} – ${formatDateOnly(localDate(new Date(Date.parse(block.endsAt) - 1), timeZone), locale, { month: 'short', day: 'numeric' })}`}
        </p>
      </div>
      {!ical && (
        <Button variant="ghost" size="icon" loading={remove.isPending} onClick={() => remove.mutate()} aria-label={t.agenda.deleteBlock}>
          {!remove.isPending && <Trash2 className="h-4 w-4" aria-hidden />}
        </Button>
      )}
    </li>
  );
}
