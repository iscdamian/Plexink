import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { CalendarDays, ExternalLink, Inbox, LogOut, Settings } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { Navigate, NavLink, Outlet, useLocation } from 'react-router';
import { Logo } from '@/components/layout/Logo';
import { LanguageToggle } from '@/components/LanguageToggle';
import { Button, Input, Notice, Select, Spinner } from '@/components/ui/primitives';
import { api } from '@/lib/api/api';
import type { Language } from '@/lib/api/types';
import { browserTimeZone } from '@/lib/datetime';
import { errorMessage, fieldError } from '@/lib/i18n/errors';
import { useT } from '@/lib/i18n/I18nProvider';
import { timeZoneOptions } from '@/lib/timezones';
import { cn } from '@/lib/cn';
import { ME_KEY, useMe } from '@/app/auth';
import { AuthShell } from '@/features/auth/SignInPage';
import { keys } from './hooks';

export default function AppLayout() {
  const me = useMe();
  const location = useLocation();
  const { t } = useT();
  if (me.isPending) return <Spinner label={t.common.loading} />;
  if (me.isError)
    return (
      <div className="mx-auto max-w-md px-5 py-16">
        <Notice tone="danger">{errorMessage(me.error, t)}</Notice>
        <Button className="mt-4" onClick={() => me.refetch()}>
          {t.common.retry}
        </Button>
      </div>
    );
  if (!me.data) return <Navigate to={`/signin?next=${encodeURIComponent(location.pathname + location.search)}`} replace />;
  if (!me.data.artist) return <Onboarding email={me.data.email} />;
  return <Shell slug={me.data.artist.slug} name={me.data.artist.displayName} />;
}

function Shell({ slug, name }: { slug: string; name: string }) {
  const { t } = useT();
  const qc = useQueryClient();
  const requests = useQuery({ queryKey: keys.requests(false), queryFn: () => api.requests(false), staleTime: 60_000 });
  const unread = requests.data?.filter((r) => !r.isRead).length ?? 0;
  const logout = useMutation({
    mutationFn: api.logout,
    onSettled: () => {
      qc.clear();
      qc.setQueryData(ME_KEY, null);
    },
  });
  const items = [
    { to: '/app/agenda', label: t.nav.agenda, icon: CalendarDays, badge: 0 },
    { to: '/app/requests', label: t.nav.requests, icon: Inbox, badge: unread },
    { to: '/app/settings', label: t.nav.settings, icon: Settings, badge: 0 },
  ];

  return (
    <div className="min-h-dvh bg-bg text-fg md:flex">
      <aside className="sticky top-0 hidden h-dvh w-60 shrink-0 flex-col border-r border-line bg-surface px-3 py-4 md:flex">
        <Logo to="/app/agenda" className="px-2" />
        <p className="mt-1 truncate px-2 text-xs text-muted">{name}</p>
        <nav aria-label={t.nav.menu} className="mt-6 flex flex-col gap-1">
          {items.map(({ to, label, icon: Icon, badge }) => (
            <NavLink
              key={to}
              to={to}
              className={({ isActive }) =>
                cn(
                  'flex min-h-11 items-center gap-3 rounded-xl px-3 text-sm font-medium transition',
                  isActive ? 'bg-accent/10 text-accent' : 'text-fg hover:bg-surface-2',
                )
              }
            >
              <Icon className="h-5 w-5" aria-hidden />
              <span className="flex-1">{label}</span>
              {badge > 0 && <span className="rounded-full bg-accent px-2 py-0.5 text-xs font-bold text-accent-fg">{badge}</span>}
            </NavLink>
          ))}
        </nav>
        <div className="mt-auto flex flex-col gap-1">
          <a
            href={`/${slug}`}
            target="_blank"
            rel="noopener noreferrer"
            className="flex min-h-11 items-center gap-3 rounded-xl px-3 text-sm text-muted hover:bg-surface-2 hover:text-fg"
          >
            <ExternalLink className="h-5 w-5" aria-hidden />
            {t.nav.publicPage}
          </a>
          <LanguageToggle className="justify-start" />
          <button
            type="button"
            onClick={() => logout.mutate()}
            className="flex min-h-11 items-center gap-3 rounded-xl px-3 text-sm text-muted hover:bg-surface-2 hover:text-fg"
          >
            <LogOut className="h-5 w-5" aria-hidden />
            {t.auth.signOut}
          </button>
        </div>
      </aside>

      <div className="flex min-w-0 flex-1 flex-col">
        <header className="sticky top-0 z-30 flex items-center justify-between border-b border-line bg-bg/90 px-3 py-1 backdrop-blur md:hidden">
          <Logo to="/app/agenda" />
          <div className="flex items-center">
            <a
              href={`/${slug}`}
              target="_blank"
              rel="noopener noreferrer"
              className="inline-flex h-11 w-11 items-center justify-center rounded-xl hover:bg-surface-2"
              aria-label={t.nav.publicPage}
            >
              <ExternalLink className="h-5 w-5" aria-hidden />
            </a>
            <LanguageToggle />
            <button
              type="button"
              onClick={() => logout.mutate()}
              className="inline-flex h-11 w-11 items-center justify-center rounded-xl hover:bg-surface-2"
              aria-label={t.auth.signOut}
            >
              <LogOut className="h-5 w-5" aria-hidden />
            </button>
          </div>
        </header>
        <main className="mx-auto w-full max-w-5xl flex-1 px-4 pt-4 pb-28 md:px-8 md:pt-8 md:pb-12">
          <Outlet />
        </main>
      </div>

      <nav
        aria-label={t.nav.menu}
        className="safe-bottom fixed inset-x-0 bottom-0 z-30 grid grid-cols-3 border-t border-line bg-surface/95 backdrop-blur md:hidden"
      >
        {items.map(({ to, label, icon: Icon, badge }) => (
          <NavLink
            key={to}
            to={to}
            className={({ isActive }) =>
              cn('relative flex min-h-16 flex-col items-center justify-center gap-0.5 text-xs font-medium', isActive ? 'text-accent' : 'text-muted')
            }
          >
            <Icon className="h-6 w-6" aria-hidden />
            {label}
            {badge > 0 && (
              <span className="absolute top-2 left-1/2 ml-2 rounded-full bg-accent px-1.5 text-[10px] font-bold text-accent-fg">{badge}</span>
            )}
          </NavLink>
        ))}
      </nav>
    </div>
  );
}

function slugify(value: string) {
  return value
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, 40);
}

function Onboarding({ email }: { email: string }) {
  const { t, apiLanguage, setLang } = useT();
  const qc = useQueryClient();
  const [slugTouched, setSlugTouched] = useState(false);
  const [form, setForm] = useState({
    displayName: '',
    slug: '',
    country: browserTimeZone().startsWith('America/Mexico') || apiLanguage === 'Es' ? 'MX' : 'US',
    timeZone: browserTimeZone(),
    language: apiLanguage as Language,
    city: '',
  });
  const create = useMutation({
    mutationFn: () => api.createProfile({ ...form, slug: form.slug.trim(), displayName: form.displayName.trim(), city: form.city.trim() || undefined }),
    onSuccess: async () => {
      setLang(form.language === 'Es' ? 'es' : 'en');
      await qc.invalidateQueries({ queryKey: ME_KEY });
    },
  });
  const submit = (e: FormEvent) => {
    e.preventDefault();
    create.mutate();
  };
  const err = (f: string) => fieldError(create.error, f);
  return (
    <AuthShell>
      <h1 className="text-2xl font-bold tracking-tight">{t.onboarding.title}</h1>
      <p className="mt-1 mb-6 text-sm text-muted">
        {t.onboarding.subtitle} <span className="block truncate text-xs">{email}</span>
      </p>
      <form onSubmit={submit} className="flex flex-col gap-4" noValidate>
        <Input
          label={t.onboarding.displayName}
          required
          value={form.displayName}
          onChange={(e) => setForm({ ...form, displayName: e.target.value, slug: slugTouched ? form.slug : slugify(e.target.value) })}
          error={err('displayName')}
        />
        <Input
          label={t.onboarding.slug}
          hint={`${window.location.host}/${form.slug || '…'} · ${t.onboarding.slugHint}`}
          required
          value={form.slug}
          onChange={(e) => {
            setSlugTouched(true);
            setForm({ ...form, slug: e.target.value.toLowerCase() });
          }}
          error={err('slug')}
          autoCapitalize="none"
          spellCheck={false}
        />
        <Select label={t.onboarding.country} value={form.country} onChange={(e) => setForm({ ...form, country: e.target.value })}>
          <option value="US">{t.onboarding.us}</option>
          <option value="MX">{t.onboarding.mx}</option>
        </Select>
        <Select label={t.onboarding.timeZone} value={form.timeZone} onChange={(e) => setForm({ ...form, timeZone: e.target.value })} error={err('timeZone')}>
          {timeZoneOptions(form.timeZone).map((z) => (
            <option key={z} value={z}>
              {z.replace(/_/g, ' ')}
            </option>
          ))}
        </Select>
        <Input label={t.onboarding.city} value={form.city} onChange={(e) => setForm({ ...form, city: e.target.value })} error={err('city')} />
        <Select label={t.onboarding.language} value={form.language} onChange={(e) => setForm({ ...form, language: e.target.value as Language })}>
          <option value="En">{t.common.english}</option>
          <option value="Es">{t.common.spanish}</option>
        </Select>
        {create.error && <Notice tone="danger">{errorMessage(create.error, t)}</Notice>}
        <Button type="submit" size="lg" loading={create.isPending} disabled={!form.displayName.trim() || !form.slug.trim()}>
          {t.onboarding.create}
        </Button>
      </form>
    </AuthShell>
  );
}

