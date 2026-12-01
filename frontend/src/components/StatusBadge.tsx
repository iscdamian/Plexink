import type { AppointmentStatus, ProjectStatus, QuoteStatus } from '@/lib/api/types';
import { useT } from '@/lib/i18n/I18nProvider';
import { Badge } from './ui/primitives';

type Tone = Parameters<typeof Badge>[0]['tone'];

const appointmentTone: Record<AppointmentStatus, Tone> = {
  Pending: 'warning',
  Confirmed: 'success',
  Completed: 'neutral',
  Cancelled: 'danger',
  NoShow: 'danger',
  Expired: 'neutral',
};
const quoteTone: Record<QuoteStatus, Tone> = {
  Draft: 'neutral',
  Sent: 'info',
  Accepted: 'success',
  Rejected: 'danger',
  Superseded: 'neutral',
  Expired: 'neutral',
};
const stageTone: Record<string, Tone> = {
  New: 'accent',
  Saved: 'info',
  Interested: 'success',
  Declined: 'neutral',
  Quoting: 'info',
  AwaitingClient: 'warning',
  AwaitingDeposit: 'warning',
  ReadyToSchedule: 'accent',
  Scheduled: 'success',
  Completed: 'neutral',
  Cancelled: 'danger',
};

export function AppointmentBadge({ status }: { status: AppointmentStatus }) {
  const { t } = useT();
  return <Badge tone={appointmentTone[status]}>{t.status.appointment[status]}</Badge>;
}

export function QuoteBadge({ status }: { status: QuoteStatus }) {
  const { t } = useT();
  return <Badge tone={quoteTone[status]}>{t.status.quote[status]}</Badge>;
}

export function StageBadge({ stage }: { stage: string | ProjectStatus }) {
  const { t } = useT();
  return <Badge tone={stageTone[stage] ?? 'neutral'}>{t.requests.stage(stage)}</Badge>;
}
