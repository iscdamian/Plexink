import { CalendarCheck2, CalendarSync, Plane, Sparkles } from 'lucide-react';
import { Navigate } from 'react-router';
import { Logo } from '@/components/layout/Logo';
import { LanguageToggle } from '@/components/LanguageToggle';
import { ButtonLink } from '@/components/ui/primitives';
import { useT } from '@/lib/i18n/I18nProvider';
import { useMe } from '@/app/auth';

export function LandingPage() {
  const { t } = useT();
  const me = useMe();
  if (me.data) return <Navigate to="/app/agenda" replace />;

  const features = [
    { icon: CalendarCheck2, title: t.landing.f1Title, body: t.landing.f1Body },
    { icon: Plane, title: t.landing.f2Title, body: t.landing.f2Body },
    { icon: Sparkles, title: t.landing.f3Title, body: t.landing.f3Body },
  ];

  return (
    <div className="min-h-dvh bg-bg text-fg">
      <header className="mx-auto flex max-w-6xl items-center justify-between px-5 py-3">
        <Logo />
        <nav className="flex items-center gap-1">
          <LanguageToggle />
          <ButtonLink to="/signin" variant="ghost">
            {t.landing.signIn}
          </ButtonLink>
        </nav>
      </header>

      <main>
        <section className="relative overflow-hidden">
          <div
            aria-hidden
            className="pointer-events-none absolute -top-40 left-1/2 h-[480px] w-[900px] -translate-x-1/2 rounded-full bg-accent/20 blur-3xl"
          />
          <div className="relative mx-auto max-w-3xl px-5 pt-16 pb-20 text-center sm:pt-24">
            <p className="mb-4 inline-flex rounded-full border border-line bg-surface px-3 py-1 text-xs font-medium text-muted">
              {t.brand.tagline} · EN / ES
            </p>
            <h1 className="font-display text-4xl leading-[1.05] font-black tracking-tight text-balance sm:text-6xl">{t.landing.heroTitle}</h1>
            <p className="mx-auto mt-5 max-w-xl text-base text-pretty text-muted sm:text-lg">{t.landing.heroBody}</p>
            <div className="mt-8 flex flex-col items-center justify-center gap-3 sm:flex-row">
              <ButtonLink to="/signin" size="lg" className="w-full sm:w-auto">
                {t.landing.start}
              </ButtonLink>
              <ButtonLink to="/signin" size="lg" variant="outline" className="w-full sm:w-auto">
                {t.landing.signIn}
              </ButtonLink>
            </div>
          </div>
        </section>

        <section className="mx-auto grid max-w-6xl gap-4 px-5 pb-12 sm:grid-cols-3">
          {features.map(({ icon: Icon, title, body }) => (
            <article key={title} className="rounded-card border border-line bg-surface p-6">
              <span className="mb-4 inline-flex h-11 w-11 items-center justify-center rounded-xl bg-accent/15 text-accent">
                <Icon className="h-5 w-5" aria-hidden />
              </span>
              <h2 className="text-lg font-semibold">{title}</h2>
              <p className="mt-2 text-sm text-muted">{body}</p>
            </article>
          ))}
        </section>

        <section className="mx-auto max-w-6xl px-5 pb-20">
          <div className="flex flex-col items-start gap-4 rounded-card border border-line bg-surface-2 p-6 sm:flex-row sm:items-center">
            <CalendarSync className="h-8 w-8 shrink-0 text-accent" aria-hidden />
            <div>
              <h2 className="font-semibold">{t.landing.gcalTitle}</h2>
              <p className="mt-1 text-sm text-muted">{t.landing.gcalBody}</p>
            </div>
          </div>
        </section>
      </main>

      <footer className="border-t border-line py-8 text-center text-xs text-muted">{t.landing.footer}</footer>
    </div>
  );
}
