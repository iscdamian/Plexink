import { useRef, type KeyboardEvent, type PointerEvent } from 'react';
import { Eraser, Minus, Plus } from 'lucide-react';
import type { BodyMark, BodyView } from '@/lib/api/types';
import { moveMark, normalizePoint, placeMark, resizeMark } from '@/lib/bodyMark';
import { useT } from '@/lib/i18n/I18nProvider';
import { Segmented } from '@/components/ui/primitives';
import { cn } from '@/lib/cn';

const VB_W = 100;
const VB_H = 200;

function Silhouette({ view }: { view: BodyView }) {
  return (
    <g fill="var(--pi-surface-2)" stroke="var(--pi-muted)" strokeWidth={0.8} strokeLinejoin="round">
      <circle cx={50} cy={16} r={10} />
      <path d="M45 25 h10 v5 h-10 z" />
      <path d="M30 32 Q50 27 70 32 L72 58 Q70 80 66 96 L34 96 Q30 80 28 58 Z" />
      <path d="M30 33 Q22 36 20 48 L16 92 Q15 100 19 101 L23 100 L27 60 Z" />
      <path d="M70 33 Q78 36 80 48 L84 92 Q85 100 81 101 L77 100 L73 60 Z" />
      <path d="M34 95 L49 95 L47 150 L45 190 Q40 194 36 191 L36 150 Z" />
      <path d="M66 95 L51 95 L53 150 L55 190 Q60 194 64 191 L64 150 Z" />
      {view === 'Front' ? (
        <g fill="none" strokeWidth={0.5} opacity={0.7}>
          <path d="M39 48 Q44 52 49 48 M51 48 Q56 52 61 48" />
          <circle cx={50} cy={74} r={0.8} />
        </g>
      ) : (
        <g fill="none" strokeWidth={0.5} opacity={0.7}>
          <path d="M50 30 L50 90" />
          <path d="M36 40 Q40 46 44 40 M56 40 Q60 46 64 40" />
        </g>
      )}
    </g>
  );
}

function MarkOval({ mark }: { mark: BodyMark }) {
  return (
    <ellipse
      cx={mark.x * VB_W}
      cy={mark.y * VB_H}
      rx={(mark.width * VB_W) / 2}
      ry={(mark.height * VB_H) / 2}
      fill="var(--pi-accent)"
      fillOpacity={0.35}
      stroke="var(--pi-accent)"
      strokeWidth={1}
    />
  );
}

const iconBtn =
  'inline-flex h-11 w-11 items-center justify-center rounded-xl border border-line text-fg hover:bg-surface-2 disabled:opacity-40';

/** Interactive Front/Back body diagram where the client places a placement oval (normalized 0–1 coordinates). */
export function BodyDiagram({
  value,
  onChange,
  view,
  onViewChange,
}: {
  value: BodyMark | null;
  onChange: (mark: BodyMark | null) => void;
  view: BodyView;
  onViewChange: (view: BodyView) => void;
}) {
  const { t } = useT();
  const boxRef = useRef<HTMLDivElement>(null);
  const viewLabel = view === 'Front' ? t.diagram.front : t.diagram.back;
  const shown = value && value.view === view ? value : null;

  const onPointerDown = (e: PointerEvent<HTMLDivElement>) => {
    const box = boxRef.current?.getBoundingClientRect();
    if (!box) return;
    const point = normalizePoint(e.clientX, e.clientY, box);
    onChange(placeMark(view, point, shown ? { width: shown.width, height: shown.height } : undefined));
  };

  const onKeyDown = (e: KeyboardEvent<HTMLDivElement>) => {
    const step = e.shiftKey ? 0.05 : 0.01;
    const deltas: Record<string, [number, number]> = {
      ArrowLeft: [-step, 0],
      ArrowRight: [step, 0],
      ArrowUp: [0, -step],
      ArrowDown: [0, step],
    };
    const delta = deltas[e.key];
    if (delta) {
      e.preventDefault();
      onChange(shown ? moveMark(shown, delta[0], delta[1]) : placeMark(view, { x: 0.5 + delta[0], y: 0.4 + delta[1] }));
    } else if (e.key === '+' || e.key === '=') {
      if (shown) onChange(resizeMark(shown, 1.2));
    } else if (e.key === '-') {
      if (shown) onChange(resizeMark(shown, 1 / 1.2));
    } else if ((e.key === 'Delete' || e.key === 'Backspace') && shown) {
      e.preventDefault();
      onChange(null);
    }
  };

  return (
    <div className="flex flex-col items-center gap-3 sm:flex-row sm:items-start">
      {/* eslint-disable jsx-a11y/no-noninteractive-element-interactions, jsx-a11y/no-noninteractive-tabindex -- 2D point picker; pointer + arrow keys handled */}
      <div
        ref={boxRef}
        role="application"
        tabIndex={0}
        aria-label={t.diagram.label(viewLabel)}
        onPointerDown={onPointerDown}
        onKeyDown={onKeyDown}
        className="relative aspect-[1/2] w-40 shrink-0 cursor-crosshair touch-none rounded-2xl border border-line bg-surface focus:outline-none focus-visible:ring-2 focus-visible:ring-accent"
      >
        <svg viewBox={`0 0 ${VB_W} ${VB_H}`} className="absolute inset-0 h-full w-full" aria-hidden>
          <Silhouette view={view} />
          {shown && <MarkOval mark={shown} />}
        </svg>
      </div>
      {/* eslint-enable jsx-a11y/no-noninteractive-element-interactions, jsx-a11y/no-noninteractive-tabindex */}
      <div className="flex flex-col gap-3">
        <Segmented
          label={t.diagram.title}
          value={view}
          onChange={onViewChange}
          options={[
            { value: 'Front', label: t.diagram.front },
            { value: 'Back', label: t.diagram.back },
          ]}
        />
        <div className="flex items-center gap-2" role="group" aria-label={t.diagram.size}>
          <button type="button" className={iconBtn} disabled={!shown} onClick={() => shown && onChange(resizeMark(shown, 1 / 1.2))} aria-label={t.diagram.smaller}>
            <Minus className="h-4 w-4" aria-hidden />
          </button>
          <button type="button" className={iconBtn} disabled={!shown} onClick={() => shown && onChange(resizeMark(shown, 1.2))} aria-label={t.diagram.bigger}>
            <Plus className="h-4 w-4" aria-hidden />
          </button>
          <button type="button" className={cn(iconBtn, 'w-auto gap-1.5 px-3 text-sm')} disabled={!value} onClick={() => onChange(null)}>
            <Eraser className="h-4 w-4" aria-hidden />
            {t.diagram.clear}
          </button>
        </div>
        {value && value.view !== view && (
          <p className="text-xs text-muted">{value.view === 'Front' ? t.diagram.front : t.diagram.back} ✓</p>
        )}
      </div>
    </div>
  );
}

/** Read-only render of a placement mark. */
export function BodyMarkView({ mark, className }: { mark: BodyMark; className?: string }) {
  const { t } = useT();
  const viewLabel = mark.view === 'Front' ? t.diagram.front : t.diagram.back;
  return (
    <figure className={cn('inline-flex flex-col items-center gap-1', className)}>
      <svg viewBox={`0 0 ${VB_W} ${VB_H}`} className="aspect-[1/2] w-20 rounded-xl border border-line bg-surface" role="img" aria-label={t.diagram.readonlyLabel(viewLabel)}>
        <Silhouette view={mark.view} />
        <MarkOval mark={mark} />
      </svg>
      <figcaption className="text-xs text-muted">{viewLabel}</figcaption>
    </figure>
  );
}
