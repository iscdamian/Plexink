import { Languages } from 'lucide-react';
import { useT } from '@/lib/i18n/I18nProvider';
import { cn } from '@/lib/cn';

export function LanguageToggle({ className, onChange }: { className?: string; onChange?: (lang: 'en' | 'es') => void }) {
  const { lang, setLang, t } = useT();
  const next = lang === 'en' ? 'es' : 'en';
  return (
    <button
      type="button"
      onClick={() => {
        setLang(next);
        onChange?.(next);
      }}
      className={cn('inline-flex min-h-11 items-center gap-1.5 rounded-xl px-3 text-sm font-medium hover:bg-surface-2', className)}
      aria-label={`${t.common.language}: ${next === 'es' ? t.common.spanish : t.common.english}`}
    >
      <Languages className="h-4 w-4" aria-hidden />
      {next.toUpperCase()}
    </button>
  );
}
