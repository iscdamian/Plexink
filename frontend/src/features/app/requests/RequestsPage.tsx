import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Bookmark, Columns3, Heart, Inbox, Layers, Link2, Search, Star, X } from 'lucide-react';
import { useEffect, useMemo, useRef, useState, type PointerEvent as ReactPointerEvent } from 'react';
import { Link } from 'react-router';
import { StageBadge } from '@/components/StatusBadge';
import { Badge, Button, EmptyState, Notice, PageHeader, Segmented, Spinner, Switch } from '@/components/ui/primitives';
import { api } from '@/lib/api/api';
import type { RequestCard, RequestView } from '@/lib/api/types';
import { formatDateOnly, formatMoney, formatRelative } from '@/lib/format';
import { errorMessage } from '@/lib/i18n/errors';
import { useT } from '@/lib/i18n/I18nProvider';
import { copyText } from '@/lib/share';
import { cn } from '@/lib/cn';
import { keys, useProfile } from '../hooks';
import { useTriage } from './useTriage';

export default function RequestsPage() {
  const { t } = useT();
  const qc = useQueryClient();
  const profile = useProfile();
  const [override, setOverride] = useState<RequestView | null>(null);
  const view: RequestView = override ?? profile.data?.preferredRequestView ?? 'Swipe';
  const [includeDeclined, setIncludeDeclined] = useState(false);
  const requests = useQuery({ queryKey: keys.requests(includeDeclined), queryFn: () => api.requests(includeDeclined) });
  const saveView = useMutation({
    mutationFn: (v: RequestView) => api.updateProfile({ preferredRequestView: v }),
    onSuccess: (p) => qc.setQueryData(keys.profile, p),
  });
  const changeView = (v: RequestView) => {
    setOverride(v);
    saveView.mutate(v);
  };

  return (
    <div>
      <PageHeader
        title={t.requests.title}
        actions={
          profile.data && (
            <Button
              variant="ghost"
              size="sm"
              onClick={() => void copyText(`${window.location.origin}/${profile.data.slug}/request`, t.common.copied)}
            >
              <Link2 className="h-4 w-4" aria-hidden />
              {t.requests.copyRequestLink}
            </Button>
          )
        }
      />
      <Segmented
        label={t.requests.title}
        value={view}
        onChange={changeView}
        className="mb-5"
        options={[
          { value: 'Swipe', label: <><Layers className="h-4 w-4" aria-hidden />{t.requests.swipe}</> },
          { value: 'Inbox', label: <><Inbox className="h-4 w-4" aria-hidden />{t.requests.inbox}</> },
          { value: 'Pipeline', label: <><Columns3 className="h-4 w-4" aria-hidden />{t.requests.pipeline}</> },
        ]}
      />
      {requests.isPending ? (
        <Spinner />
      ) : requests.isError ? (
        <Notice tone="danger">{errorMessage(requests.error, t)}</Notice>
      ) : view === 'Swipe' ? (
        <SwipeDeck cards={requests.data} />
      ) : view === 'Inbox' ? (
        <InboxList cards={requests.data} includeDeclined={includeDeclined} onIncludeDeclined={setIncludeDeclined} />
      ) : (
        <Pipeline cards={requests.data} />
      )}
    </div>
  );
}

function useCardFacts(card: RequestCard) {
  const { t, locale } = useT();
  return [
    { label: t.requests.placement, value: card.placement },
    { label: t.requests.size, value: card.size },
    { label: t.requests.style, value: card.style || null },
    { label: t.intake.color, value: t.enums.color[card.color] },
    { label: t.requests.budget, value: card.budgetMinor != null ? formatMoney(card.budgetMinor, card.budgetCurrency ?? 'USD', locale) : null },
    { label: t.requests.dates, value: card.preferredDates || null },
  ].filter((f): f is { label: string; value: string } => !!f.value);
}

const SWIPE_THRESHOLD = 110;

function SwipeDeck({ cards }: { cards: RequestCard[] }) {
  const { t } = useT();
  const [hidden, setHidden] = useState<Set<string>>(new Set());
  const { triage } = useTriage();
  const deck = useMemo(
    () => cards.filter((c) => c.triageStatus === 'New' && !hidden.has(c.id)).sort((a, b) => a.createdAt.localeCompare(b.createdAt)),
    [cards, hidden],
  );
  const top = deck[0];
  const [drag, setDrag] = useState<{ x: number; y: number } | null>(null);
  const origin = useRef<{ x: number; y: number; id: number } | null>(null);

  const act = (card: RequestCard, action: 'Decline' | 'Save' | 'Interested' | 'SuperLike') => {
    setHidden((h) => new Set(h).add(card.id));
    triage.mutate(
      { card, action },
      {
        onError: () =>
          setHidden((h) => {
            const next = new Set(h);
            next.delete(card.id);
            return next;
          }),
      },
    );
  };
  // Cards un-hide when an undo brings them back to "New" with a newer version.
  const versions = useRef(new Map<string, number>());
  useEffect(() => {
    for (const c of cards) {
      const seen = versions.current.get(c.id);
      if (seen !== undefined && c.version !== seen && c.triageStatus === 'New') {
        setHidden((h) => {
          const next = new Set(h);
          next.delete(c.id);
          return next;
        });
      }
      versions.current.set(c.id, c.version);
    }
  }, [cards]);

  useEffect(() => {
    if (!top) return;
    const onKey = (e: KeyboardEvent) => {
      const target = e.target as HTMLElement;
      if (target.closest('input, textarea, select, [role="dialog"]')) return;
      const map: Record<string, 'Decline' | 'Save' | 'Interested' | 'SuperLike'> = {
        ArrowLeft: 'Decline',
        ArrowRight: 'Interested',
        ArrowUp: 'SuperLike',
        s: 'Save',
        S: 'Save',
      };
      const action = map[e.key];
      if (action) {
        e.preventDefault();
        act(top, action);
      }
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  });

  if (!top) return <EmptyState icon={<Heart className="h-8 w-8" />} title={t.requests.allCaughtUp} />;

  const onDown = (e: ReactPointerEvent) => {
    if ((e.target as HTMLElement).closest('a, button')) return;
    origin.current = { x: e.clientX, y: e.clientY, id: e.pointerId };
    (e.currentTarget as HTMLElement).setPointerCapture(e.pointerId);
    setDrag({ x: 0, y: 0 });
  };
  const onMove = (e: ReactPointerEvent) => {
    if (!origin.current || origin.current.id !== e.pointerId) return;
    setDrag({ x: e.clientX - origin.current.x, y: e.clientY - origin.current.y });
  };
  const onUp = () => {
    const d = drag;
    origin.current = null;
    setDrag(null);
    if (!d) return;
    if (d.y < -SWIPE_THRESHOLD && Math.abs(d.y) > Math.abs(d.x)) act(top, 'SuperLike');
    else if (d.x > SWIPE_THRESHOLD) act(top, 'Interested');
    else if (d.x < -SWIPE_THRESHOLD) act(top, 'Decline');
  };
  const hint = drag ? (drag.y < -60 && Math.abs(drag.y) > Math.abs(drag.x) ? 'up' : drag.x > 60 ? 'right' : drag.x < -60 ? 'left' : null) : null;

  return (
    <div className="mx-auto flex max-w-md flex-col items-center gap-5">
      <div className="relative h-[clamp(20rem,calc(100dvh-24rem),560px)] w-full lg:h-[min(68dvh,560px)]">
        {deck[1] && <div className="absolute inset-x-3 top-3 bottom-0 rounded-3xl border border-line bg-surface-2" aria-hidden />}
        <article
          key={top.id}
          onPointerDown={onDown}
          onPointerMove={onMove}
          onPointerUp={onUp}
          onPointerCancel={onUp}
          style={drag ? { transform: `translate(${drag.x}px, ${drag.y}px) rotate(${drag.x / 20}deg)` } : undefined}
          className={cn(
            'animate-in absolute inset-0 flex touch-none flex-col overflow-hidden rounded-3xl border border-line bg-surface shadow-xl select-none',
            !drag && 'transition-transform duration-200',
          )}
          aria-label={top.clientName}
        >
          <SwipeHint hint={hint} />
          <CardBody card={top} />
        </article>
      </div>
      <div className="flex items-center justify-center gap-3">
        <RoundButton label={t.requests.decline} onClick={() => act(top, 'Decline')} className="text-danger">
          <X className="h-7 w-7" aria-hidden />
        </RoundButton>
        <RoundButton label={t.requests.save} onClick={() => act(top, 'Save')} small className="text-sky-500">
          <Bookmark className="h-5 w-5" aria-hidden />
        </RoundButton>
        <RoundButton label={t.requests.superLike} onClick={() => act(top, 'SuperLike')} small className="text-warning">
          <Star className="h-5 w-5" aria-hidden />
        </RoundButton>
        <RoundButton label={t.requests.interested} onClick={() => act(top, 'Interested')} className="text-success">
          <Heart className="h-7 w-7" aria-hidden />
        </RoundButton>
      </div>
      <p className="text-center text-xs text-muted">{t.requests.swipeHint}</p>
    </div>
  );
}

function SwipeHint({ hint }: { hint: 'up' | 'left' | 'right' | null }) {
  const { t } = useT();
  if (!hint) return null;
  const map = {
    left: { text: t.requests.decline, cls: 'left-4 border-danger text-danger -rotate-12' },
    right: { text: t.requests.interested, cls: 'right-4 border-success text-success rotate-12' },
    up: { text: t.requests.superLike, cls: 'left-1/2 -translate-x-1/2 border-warning text-warning' },
  }[hint];
  return (
    <span className={cn('pointer-events-none absolute top-6 z-10 rounded-lg border-4 bg-surface/80 px-3 py-1 text-xl font-black uppercase', map.cls)}>
      {map.text}
    </span>
  );
}

function RoundButton({
  label,
  onClick,
  children,
  small,
  className,
}: {
  label: string;
  onClick: () => void;
  children: React.ReactNode;
  small?: boolean;
  className?: string;
}) {
  return (
    <button
      type="button"
      onClick={onClick}
      aria-label={label}
      title={label}
      className={cn(
        'inline-flex items-center justify-center rounded-full border border-line bg-surface shadow-md transition hover:scale-105 active:scale-95',
        small ? 'h-12 w-12' : 'h-16 w-16',
        className,
      )}
    >
      {children}
    </button>
  );
}

function CardBody({ card }: { card: RequestCard }) {
  const { t, locale } = useT();
  const facts = useCardFacts(card);
  const [imageIndex, setImageIndex] = useState(0);
  const image = card.imageUrls[imageIndex];
  return (
    <>
      <div className="relative h-[45%] shrink-0 bg-surface-2">
        {image ? (
          <img src={image} alt="" draggable={false} className="h-full w-full object-cover" />
        ) : (
          <div className="flex h-full items-center justify-center text-sm text-muted">{t.requests.noImages}</div>
        )}
        {card.imageUrls.length > 1 && (
          <div className="absolute inset-x-0 top-2 flex justify-center gap-1">
            {card.imageUrls.map((url, i) => (
              <button
                key={url}
                type="button"
                onClick={() => setImageIndex(i)}
                aria-label={`${i + 1}/${card.imageUrls.length}`}
                className={cn('h-1.5 w-8 rounded-full', i === imageIndex ? 'bg-white' : 'bg-white/40')}
              />
            ))}
          </div>
        )}
        {card.isCoverUp && <Badge tone="warning" className="absolute bottom-2 left-2">{t.requests.coverUp}</Badge>}
      </div>
      <div className="flex min-h-0 flex-1 flex-col gap-2 overflow-y-auto p-4">
        <div className="flex items-baseline justify-between gap-2">
          <h2 className="truncate text-xl font-bold">{card.clientName}</h2>
          <span className="shrink-0 text-xs text-muted">{formatRelative(card.createdAt, locale)}</span>
        </div>
        <p className="line-clamp-4 text-sm whitespace-pre-line">{card.idea}</p>
        <dl className="mt-1 grid grid-cols-2 gap-x-3 gap-y-1.5 text-sm">
          {facts.map((f) => (
            <div key={f.label} className="min-w-0">
              <dt className="text-xs text-muted">{f.label}</dt>
              <dd className="truncate font-medium">{f.value}</dd>
            </div>
          ))}
        </dl>
        <Link to={`/app/requests/${card.id}`} className="mt-auto pt-2 text-sm font-medium text-accent hover:underline">
          {t.requests.details} →
        </Link>
      </div>
    </>
  );
}

function InboxList({
  cards,
  includeDeclined,
  onIncludeDeclined,
}: {
  cards: RequestCard[];
  includeDeclined: boolean;
  onIncludeDeclined: (v: boolean) => void;
}) {
  const { t, locale } = useT();
  const [q, setQ] = useState('');
  const list = useMemo(() => {
    const needle = q.trim().toLowerCase();
    return [...cards]
      .sort((a, b) => b.lastActivityAt.localeCompare(a.lastActivityAt))
      .filter((c) => !needle || [c.clientName, c.idea, c.style, c.placement].some((v) => v?.toLowerCase().includes(needle)));
  }, [cards, q]);
  return (
    <div className="flex flex-col gap-3">
      <div className="flex flex-wrap items-center gap-3">
        <label className="relative min-w-0 flex-1">
          <span className="sr-only">{t.common.search}</span>
          <Search className="pointer-events-none absolute top-1/2 left-3 h-4 w-4 -translate-y-1/2 text-muted" aria-hidden />
          <input
            type="search"
            value={q}
            onChange={(e) => setQ(e.target.value)}
            placeholder={t.requests.searchPlaceholder}
            className="min-h-11 w-full rounded-xl border border-line bg-surface pr-3 pl-9 text-base focus:border-accent focus:outline-none"
          />
        </label>
        <Switch checked={includeDeclined} onChange={onIncludeDeclined} label={t.requests.showDeclined} />
      </div>
      {list.length === 0 ? (
        <EmptyState icon={<Inbox className="h-8 w-8" />} title={t.requests.empty} />
      ) : (
        <ul className="divide-y divide-line overflow-hidden rounded-card border border-line bg-surface">
          {list.map((c) => (
            <li key={c.id}>
              <Link to={`/app/requests/${c.id}`} className="flex min-h-16 items-center gap-3 px-4 py-3 hover:bg-surface-2">
                <span className={cn('h-2.5 w-2.5 shrink-0 rounded-full', c.isRead ? 'bg-transparent' : 'bg-accent')} aria-label={c.isRead ? undefined : t.requests.unread} />
                {c.imageUrls[0] ? (
                  <img src={c.imageUrls[0]} alt="" loading="lazy" className="h-12 w-12 shrink-0 rounded-lg object-cover" />
                ) : (
                  <span className="h-12 w-12 shrink-0 rounded-lg bg-surface-2" aria-hidden />
                )}
                <span className="min-w-0 flex-1">
                  <span className="flex items-center gap-2">
                    <span className={cn('truncate', !c.isRead && 'font-bold')}>{c.clientName}</span>
                    <StageBadge stage={c.stage} />
                  </span>
                  <span className="block truncate text-sm text-muted">{c.idea}</span>
                </span>
                <span className="shrink-0 text-xs text-muted">{formatDateOnly(c.lastActivityAt.slice(0, 10), locale, { month: 'short', day: 'numeric' })}</span>
              </Link>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

const PIPELINE_STAGES = ['New', 'Saved', 'Interested', 'Quoting', 'AwaitingClient', 'AwaitingDeposit', 'ReadyToSchedule', 'Scheduled', 'Completed'];

function Pipeline({ cards }: { cards: RequestCard[] }) {
  const { t } = useT();
  const columns = PIPELINE_STAGES.map((stage) => ({ stage, cards: cards.filter((c) => c.stage === stage) }));
  return (
    <div className="no-scrollbar -mx-4 flex snap-x gap-3 overflow-x-auto px-4 pb-4 md:mx-0 md:px-0">
      {columns.map((col) => (
        <section key={col.stage} className="w-64 shrink-0 snap-start rounded-card bg-surface-2/60 p-2" aria-label={t.requests.stage(col.stage)}>
          <h2 className="flex items-center justify-between px-2 py-1.5 text-sm font-semibold">
            {t.requests.stage(col.stage)}
            <span className="text-xs text-muted">{col.cards.length}</span>
          </h2>
          <ul className="flex flex-col gap-2">
            {col.cards.map((c) => (
              <li key={c.id}>
                <Link
                  to={c.projectId && !['New', 'Saved', 'Interested'].includes(c.stage) ? `/app/projects/${c.projectId}` : `/app/requests/${c.id}`}
                  className="block rounded-xl border border-line bg-surface p-3 hover:border-accent"
                >
                  <p className="flex items-center gap-1.5 truncate text-sm font-semibold">
                    {!c.isRead && <span className="h-2 w-2 shrink-0 rounded-full bg-accent" aria-label={t.requests.unread} />}
                    {c.clientName}
                  </p>
                  <p className="mt-0.5 line-clamp-2 text-xs text-muted">{c.idea}</p>
                </Link>
              </li>
            ))}
          </ul>
        </section>
      ))}
    </div>
  );
}
