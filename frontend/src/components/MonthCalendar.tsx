import { ChevronLeft, ChevronRight } from 'lucide-react';
import { addDays, addMonths, endOfMonth, weekday } from '@/lib/datetime';
import { formatDateOnly } from '@/lib/format';
import { useT } from '@/lib/i18n/I18nProvider';
import { cn } from '@/lib/cn';

/** Month grid that highlights days with openings. Dates are YYYY-MM-DD strings. */
export function MonthCalendar({
  month,
  onMonthChange,
  counts,
  selected,
  onSelect,
  minMonth,
  maxMonth,
  loading,
}: {
  month: string;
  onMonthChange: (month: string) => void;
  counts: Map<string, number>;
  selected?: string | null;
  onSelect: (date: string) => void;
  minMonth?: string;
  maxMonth?: string;
  loading?: boolean;
}) {
  const { t, locale, lang } = useT();
  const firstDow = lang === 'es' ? 1 : 0;
  const lead = (weekday(month) - firstDow + 7) % 7;
  const gridStart = addDays(month, -lead);
  const last = endOfMonth(month);
  const totalDays = lead + Number(last.slice(8));
  const cells = Array.from({ length: Math.ceil(totalDays / 7) * 7 }, (_, i) => addDays(gridStart, i));
  const weekdayNames = Array.from({ length: 7 }, (_, i) =>
    formatDateOnly(addDays('2023-01-01', i + firstDow), locale, { weekday: 'narrow' }),
  );
  const canPrev = !minMonth || month > minMonth;
  const canNext = !maxMonth || month < maxMonth;

  return (
    <div className="themed-card rounded-card border border-line bg-surface p-3 sm:p-4">
      <div className="mb-2 flex items-center justify-between">
        <button
          type="button"
          className="inline-flex h-11 w-11 items-center justify-center rounded-xl hover:bg-surface-2 disabled:opacity-30"
          onClick={() => onMonthChange(addMonths(month, -1))}
          disabled={!canPrev}
          aria-label={t.booking.prevMonth}
        >
          <ChevronLeft className="h-5 w-5" aria-hidden />
        </button>
        <p className="font-semibold capitalize" aria-live="polite">
          {formatDateOnly(month, locale, { month: 'long', year: 'numeric' })}
        </p>
        <button
          type="button"
          className="inline-flex h-11 w-11 items-center justify-center rounded-xl hover:bg-surface-2 disabled:opacity-30"
          onClick={() => onMonthChange(addMonths(month, 1))}
          disabled={!canNext}
          aria-label={t.booking.nextMonth}
        >
          <ChevronRight className="h-5 w-5" aria-hidden />
        </button>
      </div>
      <div className={cn('grid grid-cols-7 gap-1 text-center', loading && 'animate-pulse')}>
        {weekdayNames.map((name, i) => (
          <div key={i} className="py-1 text-xs font-medium text-muted uppercase" aria-hidden>
            {name}
          </div>
        ))}
        {cells.map((date) => {
          const inMonth = date.slice(0, 7) === month.slice(0, 7);
          const count = counts.get(date) ?? 0;
          const isSelected = selected === date;
          if (!inMonth) return <div key={date} aria-hidden />;
          return (
            <button
              key={date}
              type="button"
              disabled={count === 0}
              onClick={() => onSelect(date)}
              aria-pressed={isSelected}
              aria-label={`${formatDateOnly(date, locale, { weekday: 'long', month: 'long', day: 'numeric' })}${count ? `, ${t.booking.openings(count)}` : ''}`}
              className={cn(
                'relative flex aspect-square min-h-11 flex-col items-center justify-center rounded-xl text-sm transition',
                count === 0 && 'text-muted/50',
                count > 0 && !isSelected && 'bg-accent/10 font-semibold text-fg hover:bg-accent/20',
                isSelected && 'bg-accent font-bold text-accent-fg',
              )}
            >
              {Number(date.slice(8))}
              {count > 0 && !isSelected && <span className="absolute bottom-1.5 h-1 w-1 rounded-full bg-accent" aria-hidden />}
            </button>
          );
        })}
      </div>
    </div>
  );
}
