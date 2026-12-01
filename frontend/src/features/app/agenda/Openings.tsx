import { useQuery } from '@tanstack/react-query';
import { Share2 } from 'lucide-react';
import { useState } from 'react';
import { Card, Notice, Select, SectionTitle, Spinner } from '@/components/ui/primitives';
import { api } from '@/lib/api/api';
import type { Service, Slot } from '@/lib/api/types';
import { buildBookingLink } from '@/lib/deeplink';
import { formatDateOnly, formatDateTime, formatTime } from '@/lib/format';
import { errorMessage } from '@/lib/i18n/errors';
import { useT } from '@/lib/i18n/I18nProvider';
import { shareOrCopy } from '@/lib/share';
import { keys } from '../hooks';

export async function shareOpening(opts: {
  slug: string;
  artistName: string;
  serviceId: string;
  slot: Pick<Slot, 'locationId' | 'startsAt' | 'timeZone'>;
  t: ReturnType<typeof useT>['t'];
  locale: string;
}) {
  const url = buildBookingLink(window.location.origin, opts.slug, {
    service: opts.serviceId,
    location: opts.slot.locationId,
    start: opts.slot.startsAt,
  });
  await shareOrCopy({
    url,
    title: opts.artistName,
    text: opts.t.agenda.shareText(opts.artistName, formatDateTime(opts.slot.startsAt, opts.slot.timeZone, opts.locale)),
    copiedMessage: opts.t.agenda.linkCopied,
  });
}

/** Free slots for one day with a "Share opening" deep link per slot. */
export function OpeningsPanel({
  date,
  services,
  slug,
  artistName,
  initialServiceId,
}: {
  date: string;
  services: Service[];
  slug: string;
  artistName: string;
  initialServiceId?: string;
}) {
  const { t, locale } = useT();
  const bookable = services.filter((s) => s.active && s.bookingMode !== 'RequestOnly');
  const [serviceId, setServiceId] = useState(initialServiceId && bookable.some((s) => s.id === initialServiceId) ? initialServiceId : (bookable[0]?.id ?? ''));
  const slots = useQuery({
    queryKey: [...keys.slots, serviceId, date],
    queryFn: () => api.artistSlots({ service: serviceId, from: date, to: date }),
    enabled: !!serviceId,
  });

  return (
    <Card as="section">
      <SectionTitle>{t.agenda.openings}</SectionTitle>
      <p className="-mt-2 mb-3 text-sm text-muted">
        {formatDateOnly(date, locale, { weekday: 'long', month: 'short', day: 'numeric' })} · {t.agenda.openingsHint}
      </p>
      {bookable.length === 0 ? (
        <Notice>{t.agenda.noBookableServices}</Notice>
      ) : (
        <>
          {bookable.length > 1 && (
            <Select label={t.agenda.openingsService} value={serviceId} onChange={(e) => setServiceId(e.target.value)} wrapperClassName="mb-3">
              {bookable.map((s) => (
                <option key={s.id} value={s.id}>
                  {s.title}
                </option>
              ))}
            </Select>
          )}
          {slots.isPending ? (
            <Spinner />
          ) : slots.isError ? (
            <Notice tone="danger">{errorMessage(slots.error, t)}</Notice>
          ) : slots.data.length === 0 ? (
            <p className="text-sm text-muted">{t.agenda.noOpenings}</p>
          ) : (
            <ul className="grid grid-cols-2 gap-2">
              {slots.data.map((slot) => (
                <li key={`${slot.locationId}-${slot.startsAt}`}>
                  <button
                    type="button"
                    onClick={() => void shareOpening({ slug, artistName, serviceId, slot, t, locale })}
                    className="flex min-h-11 w-full items-center gap-2 rounded-xl border border-line bg-surface px-3 text-sm font-semibold hover:border-accent"
                    aria-label={`${t.agenda.shareOpening}: ${formatDateTime(slot.startsAt, slot.timeZone, locale)}`}
                  >
                    {formatTime(slot.startsAt, slot.timeZone, locale)}
                    {slot.city && <span className="truncate text-xs font-normal text-muted">{slot.city}</span>}
                    <Share2 className="ml-auto h-4 w-4 shrink-0 text-accent" aria-hidden />
                  </button>
                </li>
              ))}
            </ul>
          )}
        </>
      )}
    </Card>
  );
}
