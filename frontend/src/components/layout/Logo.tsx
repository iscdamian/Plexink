import { Link } from 'react-router';
import { cn } from '@/lib/cn';

export function Logo({ to = '/', className }: { to?: string; className?: string }) {
  return (
    <Link to={to} className={cn('inline-flex min-h-11 items-center gap-2 font-display text-lg font-black tracking-tight', className)}>
      <span className="inline-flex h-8 w-8 items-center justify-center rounded-lg bg-accent text-accent-fg" aria-hidden>
        <svg viewBox="0 0 24 24" className="h-5 w-5" fill="none" stroke="currentColor" strokeWidth={2.2} strokeLinecap="round">
          <path d="M6 20 L14 6 M14 6 l3-3 l3 3 l-3 3 z M6 20 l-2 1 l1-2" />
        </svg>
      </span>
      PlexInk
    </Link>
  );
}
