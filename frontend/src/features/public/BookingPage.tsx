import { useMutation, useQuery } from '@tanstack/react-query';
import { CalendarCheck2, Clock, Hourglass, MapPin, Plane } from 'lucide-react';
import { useMemo, useRef, useState, type FormEvent } from 'react';
import { Link, useLocation, useParams } from 'react-router';
import { MonthCalendar } from '@/components/MonthCalendar';
import { Button, ButtonLink, Card, Checkbox, Input, Notice, Textarea } from '@/components/ui/primitives';
import { api } from '@/lib/api/api';
import { isApiError } from '@/lib/api/client';
import type { PublicArtist, PublicBookingResult, Slot } from '@/lib/api/types';
import { addDays, addMonths, endOfMonth, localDate, startOfMonth, todayIn } from '@/lib/datetime';
import { parseBookingLink } from '@/lib/deeplink';
import { formatDateOnly, formatDateTime, formatDuration, formatMoney, formatTime, tzLabel } from '@/lib/format';
import { useIdempotencyKey } from '@/lib/idempotency';
import { errorMessage, fieldError } from '@/lib/i18n/errors';
import { useT } from '@/lib/i18n/I18nProvider';
import { groupSlotsByDay } from '@/lib/slots';
import { cn } from '@/lib/cn';
import { PublicArtistGate, ThemedFlowShell, depositLabel, usePublicArtist } from './shared';

export default function BookingPage() {
  const { slug } = useParams();
  const query = usePublicArtist(slug);
  const { t } = useT();
  return (
    <PublicArtistGate query={query}>
      {(artist) => (
        <ThemedFlowShell artist={artist} title={t.artistPage.book}>
          <BookingFlow artist={artist} />
        </ThemedFlowShell>
      )}
    </PublicArtistGate>
  );
}

function StepTitle({ n, children }: { n: number; children: React.ReactNode }) {
  return (
    <h2 className="mb-3 flex items-center gap-2 font-display text-lg font-bold">
      <span className="inline-flex h-7 w-7 items-center justify-center rounded-full bg-accent text-sm text-accent-fg">{n}</span>
      {children}
    </h2>
  );
}

function BookingFlow({ artist }: { artist: PublicArtist }) {
  const { t, locale, apiLanguage } = useT();
  const routerLocation = useLocation();
  const [preselect] = useState(() => parseBookingLink(routerLocation.search));
  const bookable = artist.services.filter((s) => s.bookingMode !== 'RequestOnly');
  const locations = artist.locations;
  const tripsByLocation = useMemo(() => {
    const map = new Map<string, PublicArtist['trips']>();
    for (const trip of artist.trips) map.set(trip.locationId, [...(map.get(trip.locationId) ?? []), trip]);
    return map;
  }, [artist.trips]);

  const [serviceId, setServiceId] = useState<string>(() =>
    preselect.service && bookable.some((s) => s.id === preselect.service) ? preselect.service : bookable.length === 1 ? bookable[0]!.id : '',
  );
  const [locationId, setLocationId] = useState<string>(() =>
    preselect.location && locations.some((l) => l.id === preselect.location) ? preselect.location : locations.length === 1 ? locations[0]!.id : '',
  );
  const baseTz = locations.find((l) => l.id === locationId)?.timeZone ?? locations[0]?.timeZone ?? 'UTC';
  const today = todayIn(baseTz);
  const initialDate = preselect.start ? localDate(preselect.start, baseTz) : preselect.date;
  const [month, setMonth] = useState(() => startOfMonth(initialDate && initialDate >= today ? initialDate : today));
  const [selectedDate, setSelectedDate] = useState<string | null>(initialDate ?? null);
  const [selectedStart, setSelectedStart] = useState<string | null>(preselect.start ?? null);
  const [goneNotice, setGoneNotice] = useState<'deeplink' | 'conflict' | null>(preselect.start ? 'deeplink' : null);
  const [result, setResult] = useState<PublicBookingResult | null>(null);
  const detailsRef = useRef<HTMLDivElement>(null);
  const timesRef = useRef<HTMLDivElement>(null);

  const service = bookable.find((s) => s.id === serviceId);
  const from = month < today ? today : month;
  const to = endOfMonth(month);
  const slotsQuery = useQuery({
    queryKey: ['public-slots', artist.slug, serviceId, locationId, from, to],
    queryFn: () => api.publicSlots(artist.slug, { service: serviceId, location: locationId || undefined, from, to }),
    enabled: !!serviceId && from <= to,
  });
  const days = useMemo(() => groupSlotsByDay(slotsQuery.data ?? []), [slotsQuery.data]);
  const counts = useMemo(() => new Map(days.map((d) => [d.date, d.slots.length])), [days]);
  const daySlots = days.find((d) => d.date === selectedDate)?.slots ?? [];
  const selectedSlot = selectedStart ? daySlots.find((s) => Date.parse(s.startsAt) === Date.parse(selectedStart)) : undefined;
  // The deep-linked (or just-taken) slot is gone once slots have loaded and it isn't among them.
  const showGone = goneNotice !== null && !!selectedStart && slotsQuery.isSuccess && !selectedSlot;
  const multiLocationDay = new Set(daySlots.map((s) => s.locationId)).size > 1;
  const maxMonth = service ? startOfMonth(addDays(today, 365)) : undefined;

  const key = useIdempotencyKey();
  const [form, setForm] = useState({ name: '', email: '', phone: '', notes: '', consent: false });
  const book = useMutation({
    mutationFn: (slot: Slot) =>
      api.book(artist.slug, {
        serviceId,
        locationId: slot.locationId,
        startsAt: slot.startsAt,
        name: form.name.trim(),
        email: form.email.trim(),
        phone: form.phone.trim() || undefined,
        notes: form.notes.trim() || undefined,
        language: apiLanguage,
        consent: form.consent,
        idempotencyKey: key.get(),
      }),
    onSuccess: (res) => {
      key.reset();
      setResult(res);
      window.scrollTo({ top: 0, behavior: 'smooth' });
    },
    onError: (error) => {
      if (isApiError(error, 'slot_unavailable')) {
        key.reset();
        setGoneNotice('conflict');
        void slotsQuery.refetch();
        timesRef.current?.scrollIntoView({ behavior: 'smooth', block: 'start' });
      }
    },
  });

  if (result) return <BookingResult artist={artist} result={result} serviceTitle={service?.title} />;

  if (bookable.length === 0) {
    return (
      <Notice>
        <p>{t.booking.requestOnlyNote}</p>
        {artist.acceptingRequests && (
          <ButtonLink to={`/${artist.slug}/request`} className="mt-3">
            {t.booking.goToRequest}
          </ButtonLink>
        )}
      </Notice>
    );
  }

  const pickService = (id: string) => {
    setServiceId(id);
    setSelectedStart(null);
    setGoneNotice(null);
  };
  const pickLocation = (id: string) => {
    setLocationId(id);
    setSelectedStart(null);
    setGoneNotice(null);
  };
  const pickDate = (date: string) => {
    setSelectedDate(date);
    setSelectedStart(null);
    setGoneNotice(null);
    requestAnimationFrame(() => timesRef.current?.scrollIntoView({ behavior: 'smooth', block: 'start' }));
  };
  const pickSlot = (slot: Slot) => {
    setSelectedStart(slot.startsAt);
    setGoneNotice(null);
    book.reset();
    requestAnimationFrame(() => detailsRef.current?.scrollIntoView({ behavior: 'smooth', block: 'start' }));
  };
  const submit = (e: FormEvent) => {
    e.preventDefault();
    if (selectedSlot) book.mutate(selectedSlot);
  };

  let step = 1;
  const tz = daySlots[0]?.timeZone ?? baseTz;
  const browserTz = Intl.DateTimeFormat().resolvedOptions().timeZone;

  return (
    <div className="flex flex-col gap-8">
      <section>
        <StepTitle n={step++}>{t.booking.stepService}</StepTitle>
        <div className="grid gap-2" role="radiogroup" aria-label={t.booking.stepService}>
          {bookable.map((s) => {
            const deposit = depositLabel(s, artist.currency, t, locale);
            const active = s.id === serviceId;
            return (
              <button
                key={s.id}
                type="button"
                role="radio"
                aria-checked={active}
                onClick={() => pickService(s.id)}
                className={cn(
                  'themed-card flex min-h-14 flex-col gap-1 rounded-card border bg-surface p-4 text-left transition',
                  active ? 'border-accent ring-2 ring-accent/30' : 'border-line hover:border-muted',
                )}
              >
                <span className="flex items-start justify-between gap-3">
                  <span className="font-semibold">{s.title}</span>
                  {s.priceMinor != null && <span className="shrink-0 font-semibold">{formatMoney(s.priceMinor, artist.currency, locale)}</span>}
                </span>
                <span className="flex flex-wrap gap-x-3 text-xs text-muted">
                  <span className="inline-flex items-center gap-1">
                    <Clock className="h-3.5 w-3.5" aria-hidden />
                    {formatDuration(s.durationMinutes)}
                  </span>
                  <span>{s.bookingMode === 'Instant' ? t.booking.instant : t.booking.approval}</span>
                  {deposit && <span>{deposit}</span>}
                </span>
              </button>
            );
          })}
        </div>
      </section>

      {service && locations.length > 1 && (
        <section>
          <StepTitle n={step++}>{t.booking.stepLocation}</StepTitle>
          <div className="flex flex-wrap gap-2" role="radiogroup" aria-label={t.booking.stepLocation}>
            {[{ id: '', name: t.booking.anyLocation, city: undefined as string | undefined }, ...locations].map((l) => {
              const trips = l.id ? tripsByLocation.get(l.id) : undefined;
              const active = l.id === locationId;
              return (
                <button
                  key={l.id || 'any'}
                  type="button"
                  role="radio"
                  aria-checked={active}
                  onClick={() => pickLocation(l.id)}
                  className={cn(
                    'flex min-h-11 flex-col items-start rounded-xl border px-3.5 py-2 text-left text-sm transition',
                    active ? 'border-accent bg-accent/10 ring-2 ring-accent/30' : 'border-line bg-surface hover:border-muted',
                  )}
                >
                  <span className="flex items-center gap-1.5 font-semibold">
                    {trips ? <Plane className="h-3.5 w-3.5 text-accent" aria-hidden /> : l.id ? <MapPin className="h-3.5 w-3.5" aria-hidden /> : null}
                    {l.city || l.name}
                  </span>
                  {l.id && l.city && <span className="text-xs text-muted">{l.name}</span>}
                  {trips?.map((trip, i) => (
                    <span key={i} className="text-xs font-medium text-accent">
                      {t.booking.trip}
                      {trip.from ? ` · ${formatDateOnly(trip.from, locale, { month: 'short', day: 'numeric' })}` : ''}
                      {trip.until ? ` – ${formatDateOnly(trip.until, locale, { month: 'short', day: 'numeric' })}` : ''}
                    </span>
                  ))}
                </button>
              );
            })}
          </div>
        </section>
      )}

      {service && (
        <section>
          <StepTitle n={step++}>{t.booking.stepDate}</StepTitle>
          <MonthCalendar
            month={month}
            onMonthChange={setMonth}
            counts={counts}
            selected={selectedDate}
            onSelect={pickDate}
            minMonth={startOfMonth(today)}
            maxMonth={maxMonth}
            loading={slotsQuery.isFetching}
          />
          {slotsQuery.isError && (
            <Notice tone="danger" className="mt-3">
              {errorMessage(slotsQuery.error, t)}
            </Notice>
          )}
          {slotsQuery.isSuccess && days.length === 0 && (
            <div className="mt-3 flex items-center justify-between gap-3 text-sm text-muted">
              <span>{t.booking.noOpeningsMonth}</span>
              <Button variant="outline" size="sm" onClick={() => setMonth(addMonths(month, 1))} disabled={!!maxMonth && month >= maxMonth}>
                {t.booking.nextMonth}
              </Button>
            </div>
          )}
        </section>
      )}

      {service && selectedDate && (
        <section ref={timesRef} className="scroll-mt-20">
          <StepTitle n={step++}>{t.booking.stepTime}</StepTitle>
          <p className="-mt-2 mb-3 text-sm text-muted">
            {formatDateOnly(selectedDate, locale, { weekday: 'long', month: 'long', day: 'numeric' })} · {t.common.timesIn(tzLabel(tz, locale))}
          </p>
          {showGone && (
            <Notice tone="warning" className="mb-3">
              {goneNotice === 'conflict' ? t.errors.slotUnavailable : daySlots.length ? t.booking.slotGone : t.booking.slotGoneNone}
            </Notice>
          )}
          {slotsQuery.isSuccess && daySlots.length === 0 && !showGone && <p className="text-sm text-muted">{t.booking.noTimes}</p>}
          <div className="grid grid-cols-3 gap-2 sm:grid-cols-4">
            {daySlots.map((slot) => {
              const active = selectedSlot === slot;
              return (
                <button
                  key={`${slot.locationId}-${slot.startsAt}`}
                  type="button"
                  onClick={() => pickSlot(slot)}
                  aria-pressed={active}
                  className={cn(
                    'flex min-h-12 flex-col items-center justify-center rounded-xl border px-2 py-1.5 text-sm font-semibold transition',
                    active ? 'border-accent bg-accent text-accent-fg' : 'border-line bg-surface hover:border-accent',
                  )}
                >
                  {formatTime(slot.startsAt, slot.timeZone, locale)}
                  {multiLocationDay && <span className={cn('text-[11px] font-normal', active ? 'opacity-80' : 'text-muted')}>{slot.city || slot.locationName}</span>}
                </button>
              );
            })}
          </div>
          {browserTz && browserTz !== tz && daySlots.length > 0 && <p className="mt-2 text-xs text-muted">{t.common.timesIn(tz)}</p>}
        </section>
      )}

      {service && selectedSlot && (
        <section ref={detailsRef} className="scroll-mt-20">
          <StepTitle n={step++}>{t.booking.stepDetails}</StepTitle>
          <Card className="mb-4 bg-surface-2">
            <p className="text-xs font-semibold tracking-wide text-muted uppercase">{t.booking.summary}</p>
            <p className="mt-1 font-semibold">{service.title}</p>
            <p className="text-sm">{formatDateTime(selectedSlot.startsAt, selectedSlot.timeZone, locale)}</p>
            <p className="text-sm text-muted">
              {[selectedSlot.locationName, selectedSlot.city].filter(Boolean).join(' · ')} · {formatDuration(service.durationMinutes)}
            </p>
            {service.depositKind !== 'None' && <p className="mt-2 text-xs text-muted">{t.booking.depositNote}</p>}
          </Card>
          <form onSubmit={submit} className="flex flex-col gap-4" noValidate>
            <Input
              label={t.booking.name}
              autoComplete="name"
              required
              value={form.name}
              onChange={(e) => setForm({ ...form, name: e.target.value })}
              error={fieldError(book.error, 'name')}
            />
            <Input
              label={t.booking.email}
              type="email"
              autoComplete="email"
              inputMode="email"
              required
              value={form.email}
              onChange={(e) => setForm({ ...form, email: e.target.value })}
              error={fieldError(book.error, 'email')}
            />
            <Input
              label={
                <>
                  {t.booking.phone} <span className="font-normal text-muted">({t.common.optional})</span>
                </>
              }
              type="tel"
              autoComplete="tel"
              value={form.phone}
              onChange={(e) => setForm({ ...form, phone: e.target.value })}
              error={fieldError(book.error, 'phone')}
            />
            <Textarea
              label={
                <>
                  {t.booking.notes} <span className="font-normal text-muted">({t.common.optional})</span>
                </>
              }
              value={form.notes}
              onChange={(e) => setForm({ ...form, notes: e.target.value })}
              maxLength={2000}
            />
            <Checkbox
              label={t.booking.consent}
              checked={form.consent}
              onChange={(e) => setForm({ ...form, consent: e.target.checked })}
              error={fieldError(book.error, 'consent')}
            />
            {book.error && !isApiError(book.error, 'slot_unavailable') && <Notice tone="danger">{errorMessage(book.error, t)}</Notice>}
            <Button
              type="submit"
              size="lg"
              loading={book.isPending}
              disabled={!form.name.trim() || !form.email.includes('@') || !form.consent}
            >
              {service.bookingMode === 'Instant' ? t.booking.confirm : t.booking.requestBooking}
            </Button>
          </form>
        </section>
      )}
    </div>
  );
}

function BookingResult({ artist, result, serviceTitle }: { artist: PublicArtist; result: PublicBookingResult; serviceTitle?: string }) {
  const { t, locale } = useT();
  const confirmed = result.status === 'Confirmed';
  return (
    <div className="animate-in flex flex-col items-center gap-4 py-6 text-center">
      <span className={cn('inline-flex h-16 w-16 items-center justify-center rounded-full', confirmed ? 'bg-success/15 text-success' : 'bg-warning/15 text-warning')}>
        {confirmed ? <CalendarCheck2 className="h-8 w-8" aria-hidden /> : <Hourglass className="h-8 w-8" aria-hidden />}
      </span>
      <h2 className="font-display text-2xl font-black">{confirmed ? t.booking.confirmedTitle : t.booking.pendingTitle}</h2>
      <Card className="w-full text-left">
        {serviceTitle && <p className="font-semibold">{serviceTitle}</p>}
        <p>{formatDateTime(result.startsAt, result.timeZone, locale)}</p>
        <p className="text-sm text-muted">{t.common.timesIn(tzLabel(result.timeZone, locale))}</p>
      </Card>
      <p className="text-sm text-muted">{confirmed ? t.booking.confirmedBody : t.booking.pendingBody}</p>
      <ButtonLink to={`/c/${result.portalToken}`} size="lg" className="w-full sm:w-auto">
        {t.booking.portal}
      </ButtonLink>
      <Link to={`/${artist.slug}`} className="text-sm text-muted underline-offset-4 hover:underline">
        {t.booking.bookAnother}
      </Link>
    </div>
  );
}
