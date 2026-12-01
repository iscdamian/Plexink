import { ButtonLink } from '@/components/ui/primitives';
import { useT } from '@/lib/i18n/I18nProvider';

export function NotFoundPage({ message }: { message?: string }) {
  const { t } = useT();
  return (
    <main className="mx-auto flex min-h-[60dvh] max-w-md flex-col items-center justify-center gap-3 px-5 text-center">
      <p className="font-display text-6xl font-black text-muted">404</p>
      <h1 className="text-xl font-semibold">{message ?? t.common.notFound}</h1>
      <p className="text-sm text-muted">{t.common.notFoundBody}</p>
      <ButtonLink to="/" variant="outline" className="mt-2">
        {t.common.backHome}
      </ButtonLink>
    </main>
  );
}
