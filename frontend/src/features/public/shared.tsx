import { useQuery } from '@tanstack/react-query';
import { ArrowLeft } from 'lucide-react';
import { useEffect, type ReactNode } from 'react';
import { Link } from 'react-router';
import { LanguageToggle } from '@/components/LanguageToggle';
import { NotFoundPage } from '@/components/layout/NotFoundPage';
import { Button, Notice, Spinner } from '@/components/ui/primitives';
import { api } from '@/lib/api/api';
import { isApiError } from '@/lib/api/client';
import type { PublicArtist, PublicService } from '@/lib/api/types';
import { errorMessage } from '@/lib/i18n/errors';
import { hasStoredLang, toLang, useT } from '@/lib/i18n/I18nProvider';
import { formatMoney } from '@/lib/format';

export function usePublicArtist(slug: string | undefined) {
  const { setLang } = useT();
  const query = useQuery({
    queryKey: ['public-artist', slug],
    queryFn: () => api.publicArtist(slug!),
    enabled: !!slug,
  });
  const language = query.data?.language;
  useEffect(() => {
    // Visitors who never chose a language see the artist's language.
    if (language && !hasStoredLang()) setLang(toLang(language), false);
  }, [language, setLang]);
  return query;
}

/** Loading / not-found / error states for public artist pages; renders children once the artist is loaded. */
export function PublicArtistGate({
  query,
  children,
}: {
  query: ReturnType<typeof usePublicArtist>;
  children: (artist: PublicArtist) => ReactNode;
}) {
  const { t } = useT();
  if (query.isPending) return <Spinner />;
  if (query.isError) {
    if (isApiError(query.error, 'not_found')) return <NotFoundPage message={t.artistPage.unavailable} />;
    return (
      <div className="mx-auto max-w-md px-5 py-16">
        <Notice tone="danger">{errorMessage(query.error, t)}</Notice>
        <Button className="mt-4" onClick={() => query.refetch()}>
          {t.common.retry}
        </Button>
      </div>
    );
  }
  return <>{children(query.data)}</>;
}

/** Themed wrapper for booking / intake pages (theme only: custom CSS is reserved for the portfolio page). */
export function ThemedFlowShell({ artist, title, children }: { artist: PublicArtist; title: string; children: ReactNode }) {
  const { t } = useT();
  return (
    <div data-theme={artist.themeKey} className="min-h-dvh">
      <header className="sticky top-0 z-20 border-b border-line bg-bg/90 backdrop-blur">
        <div className="mx-auto flex max-w-2xl items-center gap-2 px-3 py-2">
          <Link
            to={`/${artist.slug}`}
            className="inline-flex h-11 w-11 items-center justify-center rounded-xl hover:bg-surface-2"
            aria-label={`${t.common.back}: ${artist.displayName}`}
          >
            <ArrowLeft className="h-5 w-5" aria-hidden />
          </Link>
          <div className="min-w-0 flex-1">
            <p className="truncate text-xs text-muted">{artist.displayName}</p>
            <h1 className="truncate font-display text-base leading-tight font-bold">{title}</h1>
          </div>
          <LanguageToggle />
        </div>
      </header>
      <main className="mx-auto max-w-2xl px-4 pt-5 pb-24">{children}</main>
      <footer className="pb-8 text-center text-xs text-muted">{t.common.poweredBy}</footer>
    </div>
  );
}

export function depositLabel(service: PublicService, currency: string, t: ReturnType<typeof useT>['t'], locale: string): string | null {
  if (service.depositKind === 'Fixed') return t.artistPage.deposit(formatMoney(service.depositValue, currency, locale));
  if (service.depositKind === 'Percent') return t.artistPage.depositPercent(service.depositValue);
  return null;
}
