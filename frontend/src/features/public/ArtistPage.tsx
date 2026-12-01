import { AtSign, CalendarPlus, Clock, MapPin, PenLine, Plane } from 'lucide-react';
import { useState } from 'react';
import { useParams } from 'react-router';
import { LanguageToggle } from '@/components/LanguageToggle';
import { ButtonLink } from '@/components/ui/primitives';
import { Modal } from '@/components/ui/Modal';
import type { PortfolioItem, PublicArtist } from '@/lib/api/types';
import { formatDateOnly, formatDuration, formatMoney } from '@/lib/format';
import { useT } from '@/lib/i18n/I18nProvider';
import { PublicArtistGate, depositLabel, usePublicArtist } from './shared';

export default function ArtistPage() {
  const { slug } = useParams();
  const query = usePublicArtist(slug);
  return <PublicArtistGate query={query}>{(artist) => <ArtistPortfolio artist={artist} />}</PublicArtistGate>;
}

/** The public portfolio page. Rendered inside `.pi-portfolio`, the only place the artist's published custom CSS applies. */
export function ArtistPortfolio({ artist, customCss, preview }: { artist: PublicArtist; customCss?: string; preview?: boolean }) {
  const { t, locale } = useT();
  const [zoom, setZoom] = useState<PortfolioItem | null>(null);
  const css = preview ? customCss : artist.customCss;
  const bookable = artist.services.filter((s) => s.bookingMode !== 'RequestOnly');
  const base = `/${artist.slug}`;
  const home = artist.locations[0];
  const tripRange = (from?: string, until?: string) => {
    const f = from ? formatDateOnly(from, locale, { month: 'short', day: 'numeric' }) : null;
    const u = until ? formatDateOnly(until, locale, { month: 'short', day: 'numeric', year: 'numeric' }) : null;
    if (f && u) return t.artistPage.dateRange(f, u);
    if (f) return t.artistPage.onwards(f);
    return u ? t.artistPage.until(u) : '';
  };

  return (
    <div data-theme={artist.themeKey} className={preview ? 'pi-portfolio' : 'pi-portfolio min-h-dvh'}>
      {css && <style>{`.pi-portfolio { ${css} }`}</style>}
      <div className="pi-header mx-auto flex max-w-5xl items-center justify-end px-4 pt-3">
        {!preview && <LanguageToggle />}
      </div>
      <header className="pi-hero mx-auto max-w-5xl px-5 pt-6 pb-8 sm:pt-10">
        <h1 className="pi-name font-display text-4xl font-black tracking-tight text-balance sm:text-6xl">{artist.displayName}</h1>
        <div className="mt-3 flex flex-wrap items-center gap-x-4 gap-y-1 text-sm text-muted">
          {home && (
            <span className="inline-flex items-center gap-1.5">
              <MapPin className="h-4 w-4" aria-hidden />
              {[home.city, home.country].filter(Boolean).join(', ')}
            </span>
          )}
          {artist.instagramHandle && (
            <a
              href={`https://instagram.com/${artist.instagramHandle.replace(/^@/, '')}`}
              target="_blank"
              rel="noopener noreferrer"
              className="inline-flex min-h-11 items-center gap-1.5 hover:text-fg"
            >
              <AtSign className="h-4 w-4" aria-hidden />
              {artist.instagramHandle.replace(/^@/, '')}
              <span className="sr-only">({t.artistPage.instagram})</span>
            </a>
          )}
        </div>
        {artist.bio && <p className="pi-bio mt-4 max-w-2xl text-base whitespace-pre-line text-pretty sm:text-lg">{artist.bio}</p>}
        <div className="pi-ctas mt-6 flex flex-col gap-3 sm:flex-row">
          {bookable.length > 0 && (
            <ButtonLink to={`${base}/book`} size="lg" className="pi-cta-book" tabIndex={preview ? -1 : undefined}>
              <CalendarPlus className="h-5 w-5" aria-hidden />
              {t.artistPage.book}
            </ButtonLink>
          )}
          {artist.acceptingRequests && (
            <ButtonLink to={`${base}/request`} size="lg" variant={bookable.length ? 'outline' : 'primary'} className="pi-cta-request" tabIndex={preview ? -1 : undefined}>
              <PenLine className="h-5 w-5" aria-hidden />
              {t.artistPage.request}
            </ButtonLink>
          )}
        </div>
        {!artist.acceptingRequests && <p className="mt-3 text-sm text-muted">{t.artistPage.notAccepting}</p>}
      </header>

      {artist.trips.length > 0 && (
        <section className="pi-travel mx-auto max-w-5xl px-5 pb-8" aria-labelledby="pi-travel-h">
          <h2 id="pi-travel-h" className="mb-3 font-display text-xl font-bold">
            {t.artistPage.travel}
          </h2>
          <ul className="no-scrollbar -mx-5 flex snap-x gap-3 overflow-x-auto px-5 pb-1">
            {artist.trips.map((trip, i) => (
              <li key={`${trip.locationId}-${trip.from ?? i}`} className="themed-card min-w-[240px] snap-start rounded-card border border-line bg-surface p-4">
                <p className="flex items-center gap-1.5 text-xs font-semibold tracking-wide text-accent uppercase">
                  <Plane className="h-3.5 w-3.5" aria-hidden />
                  {t.artistPage.guestSpot}
                </p>
                <p className="mt-1 text-lg font-semibold">{trip.city || trip.locationName}</p>
                <p className="text-sm text-muted">{trip.label || trip.locationName}</p>
                <p className="mt-2 text-sm font-medium">{tripRange(trip.from, trip.until)}</p>
              </li>
            ))}
          </ul>
        </section>
      )}

      {artist.services.length > 0 && (
        <section className="pi-services mx-auto max-w-5xl px-5 pb-8" aria-labelledby="pi-services-h">
          <h2 id="pi-services-h" className="mb-3 font-display text-xl font-bold">
            {t.artistPage.services}
          </h2>
          <ul className="grid gap-3 sm:grid-cols-2">
            {artist.services.map((s) => {
              const deposit = depositLabel(s, artist.currency, t, locale);
              return (
                <li key={s.id} className="themed-card flex flex-col gap-1 rounded-card border border-line bg-surface p-4">
                  <div className="flex items-start justify-between gap-3">
                    <p className="font-semibold">{s.title}</p>
                    {s.priceMinor != null && <p className="shrink-0 font-semibold">{formatMoney(s.priceMinor, artist.currency, locale)}</p>}
                  </div>
                  {s.description && <p className="text-sm text-muted">{s.description}</p>}
                  <p className="mt-1 flex flex-wrap items-center gap-x-3 text-xs text-muted">
                    <span className="inline-flex items-center gap-1">
                      <Clock className="h-3.5 w-3.5" aria-hidden />
                      {formatDuration(s.durationMinutes)}
                    </span>
                    {deposit && <span>{deposit}</span>}
                    <span>{t.enums.bookingMode[s.bookingMode]}</span>
                  </p>
                </li>
              );
            })}
          </ul>
        </section>
      )}

      <section className="pi-gallery mx-auto max-w-5xl px-5 pb-16" aria-labelledby="pi-portfolio-h">
        <h2 id="pi-portfolio-h" className="mb-3 font-display text-xl font-bold">
          {t.artistPage.portfolio}
        </h2>
        {artist.portfolio.length === 0 ? (
          <p className="text-sm text-muted">{t.artistPage.noPortfolio}</p>
        ) : (
          <ul className="grid grid-cols-2 gap-2 sm:grid-cols-3 sm:gap-3">
            {artist.portfolio.map((item) => (
              <li key={item.id}>
                <button
                  type="button"
                  onClick={() => setZoom(item)}
                  className="group block aspect-square w-full overflow-hidden rounded-card bg-surface-2"
                  aria-label={item.caption || t.artistPage.portfolio}
                >
                  <img src={item.url} alt={item.caption ?? ''} loading="lazy" className="h-full w-full object-cover transition group-hover:scale-105" />
                </button>
              </li>
            ))}
          </ul>
        )}
      </section>
      {!preview && <footer className="pb-8 text-center text-xs text-muted">{t.common.poweredBy}</footer>}

      <Modal open={!!zoom} onOpenChange={(open) => !open && setZoom(null)} title={zoom?.caption || artist.displayName}>
        {zoom && <img src={zoom.url} alt={zoom.caption ?? ''} className="max-h-[70dvh] w-full rounded-xl object-contain" />}
      </Modal>
    </div>
  );
}
