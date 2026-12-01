import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ArrowLeft, Bookmark, FolderOpen, Heart, Mail, Phone, Star, Undo2, X } from 'lucide-react';
import { useEffect } from 'react';
import { Link, useNavigate, useParams } from 'react-router';
import { BodyMarkView } from '@/components/BodyDiagram';
import { MessageThread } from '@/components/MessageThread';
import { StageBadge } from '@/components/StatusBadge';
import { Badge, Button, Card, Notice, SectionTitle, Spinner } from '@/components/ui/primitives';
import { api } from '@/lib/api/api';
import type { RequestDetail } from '@/lib/api/types';
import { formatDateTime, formatMoney } from '@/lib/format';
import { errorMessage } from '@/lib/i18n/errors';
import { useT } from '@/lib/i18n/I18nProvider';
import { showToast } from '@/lib/toast';
import { keys, useProfile } from '../hooks';
import { useTriage } from './useTriage';

export default function RequestDetailPage() {
  const { id = '' } = useParams();
  const { t } = useT();
  const qc = useQueryClient();
  const detail = useQuery({ queryKey: keys.request(id), queryFn: () => api.request(id) });
  const loaded = detail.isSuccess;
  useEffect(() => {
    // Opening the detail marks it read server-side; refresh the list's unread dots/badge.
    if (loaded) void qc.invalidateQueries({ queryKey: keys.requestsAll });
  }, [loaded, id, qc]);

  return (
    <div>
      <Link to="/app/requests" className="mb-3 inline-flex min-h-11 items-center gap-1.5 text-sm text-muted hover:text-fg">
        <ArrowLeft className="h-4 w-4" aria-hidden />
        {t.requests.title}
      </Link>
      {detail.isPending ? <Spinner /> : detail.isError ? <Notice tone="danger">{errorMessage(detail.error, t)}</Notice> : <Detail detail={detail.data} />}
    </div>
  );
}

function Detail({ detail }: { detail: RequestDetail }) {
  const { t, locale } = useT();
  const qc = useQueryClient();
  const navigate = useNavigate();
  const profile = useProfile();
  const tz = profile.data?.timeZone ?? Intl.DateTimeFormat().resolvedOptions().timeZone;
  const r = detail.request;
  const { triage, undo } = useTriage();
  const send = useMutation({
    mutationFn: (body: string) => api.artistMessage(r.id, body),
    onSuccess: () => qc.invalidateQueries({ queryKey: keys.request(r.id) }),
  });
  const openProject = useMutation({
    mutationFn: () => api.openProject(r.id),
    onSuccess: (p) => {
      void qc.invalidateQueries({ queryKey: keys.requestsAll });
      navigate(`/app/projects/${p.id}`);
    },
    onError: (error) => showToast({ title: errorMessage(error, t), variant: 'error' }),
  });

  const facts = [
    { label: t.requests.placement, value: r.placement },
    { label: t.requests.size, value: r.size },
    { label: t.requests.style, value: r.style },
    { label: t.intake.color, value: t.enums.color[r.color] },
    { label: t.requests.coverUp, value: r.isCoverUp ? t.common.yes : t.common.no },
    { label: t.requests.budget, value: r.budgetMinor != null ? formatMoney(r.budgetMinor, r.budgetCurrency ?? 'USD', locale) : null },
    { label: t.requests.dates, value: r.preferredDates },
    { label: t.requests.flexibility, value: detail.dateFlexibility },
  ].filter((f) => f.value);

  const canUndo = detail.actions.some((a) => a.canUndo);

  return (
    <div className="grid gap-5 lg:grid-cols-[1fr_340px]">
      <div className="flex flex-col gap-5">
        <div>
          <div className="flex flex-wrap items-center gap-2">
            <h1 className="text-2xl font-bold tracking-tight sm:text-3xl">{r.clientName}</h1>
            <StageBadge stage={r.stage} />
          </div>
          <p className="mt-1 text-sm text-muted">{t.requests.received(formatDateTime(r.createdAt, tz, locale))}</p>
        </div>

        <div className="flex flex-wrap gap-2">
          {r.triageStatus !== 'Declined' && (
            <Button variant="outline" onClick={() => triage.mutate({ card: r, action: 'Decline' })} disabled={triage.isPending}>
              <X className="h-4 w-4 text-danger" aria-hidden />
              {t.requests.decline}
            </Button>
          )}
          {r.triageStatus === 'New' && (
            <Button variant="outline" onClick={() => triage.mutate({ card: r, action: 'Save' })} disabled={triage.isPending}>
              <Bookmark className="h-4 w-4 text-sky-500" aria-hidden />
              {t.requests.save}
            </Button>
          )}
          {(r.triageStatus === 'New' || r.triageStatus === 'Saved') && (
            <Button variant="outline" onClick={() => triage.mutate({ card: r, action: 'Interested' })} disabled={triage.isPending}>
              <Heart className="h-4 w-4 text-success" aria-hidden />
              {t.requests.interested}
            </Button>
          )}
          {!r.projectId && r.triageStatus !== 'Declined' && (
            <Button variant="outline" onClick={() => triage.mutate({ card: r, action: 'SuperLike' })} disabled={triage.isPending}>
              <Star className="h-4 w-4 text-warning" aria-hidden />
              {t.requests.superLike}
            </Button>
          )}
          {r.projectId ? (
            <Button onClick={() => navigate(`/app/projects/${r.projectId}`)}>
              <FolderOpen className="h-4 w-4" aria-hidden />
              {t.requests.openProject}
            </Button>
          ) : (
            r.triageStatus === 'Interested' && (
              <Button loading={openProject.isPending} onClick={() => openProject.mutate()}>
                <FolderOpen className="h-4 w-4" aria-hidden />
                {t.requests.startQuote}
              </Button>
            )
          )}
          {canUndo && (
            <Button variant="ghost" loading={undo.isPending} onClick={() => undo.mutate(r.id)}>
              <Undo2 className="h-4 w-4" aria-hidden />
              {t.common.undo}
            </Button>
          )}
        </div>

        <Card>
          <p className="whitespace-pre-line">{r.idea}</p>
          <div className="mt-4 flex items-start gap-4">
            <dl className="grid flex-1 grid-cols-1 gap-x-4 gap-y-2 text-sm sm:grid-cols-2">
              {facts.map((f) => (
                <div key={f.label}>
                  <dt className="text-xs text-muted">{f.label}</dt>
                  <dd className="font-medium">{f.value}</dd>
                </div>
              ))}
            </dl>
            {r.mark && <BodyMarkView mark={r.mark} />}
          </div>
        </Card>

        {r.imageUrls.length > 0 ? (
          <ul className="grid grid-cols-2 gap-2 sm:grid-cols-3">
            {r.imageUrls.map((url) => (
              <li key={url}>
                <a href={url} target="_blank" rel="noopener noreferrer" className="block aspect-square overflow-hidden rounded-card bg-surface-2">
                  <img src={url} alt="" loading="lazy" className="h-full w-full object-cover" />
                </a>
              </li>
            ))}
          </ul>
        ) : (
          <p className="text-sm text-muted">{t.requests.noImages}</p>
        )}

        <Card as="section">
          <SectionTitle>{t.requests.messages}</SectionTitle>
          <MessageThread
            messages={detail.messages}
            self="Artist"
            onSend={(body) => send.mutateAsync(body)}
            sending={send.isPending}
            error={send.error ? errorMessage(send.error, t) : null}
            placeholder={t.requests.writeMessage}
            emptyText={t.requests.noMessages}
            labels={{ self: t.portal.you, other: r.clientName }}
          />
        </Card>
      </div>

      <div className="flex flex-col gap-5">
        <Card as="section">
          <SectionTitle>{t.requests.client}</SectionTitle>
          <ul className="flex flex-col gap-1 text-sm">
            <li>
              <a href={`mailto:${detail.clientEmail}`} className="inline-flex min-h-11 items-center gap-2 break-all hover:text-accent">
                <Mail className="h-4 w-4 shrink-0 text-muted" aria-hidden />
                {detail.clientEmail}
              </a>
            </li>
            {detail.clientPhone && (
              <li>
                <a href={`tel:${detail.clientPhone}`} className="inline-flex min-h-11 items-center gap-2 hover:text-accent">
                  <Phone className="h-4 w-4 shrink-0 text-muted" aria-hidden />
                  {detail.clientPhone}
                </a>
              </li>
            )}
            <li className="text-muted">
              {t.common.language}: {detail.language === 'Es' ? t.common.spanish : t.common.english}
            </li>
          </ul>
        </Card>
        <Card as="section">
          <SectionTitle>{t.requests.history}</SectionTitle>
          {detail.actions.length === 0 ? (
            <p className="text-sm text-muted">—</p>
          ) : (
            <ol className="flex flex-col gap-2 text-sm">
              {[...detail.actions].reverse().map((a) => (
                <li key={a.id} className="flex items-center justify-between gap-2">
                  <span className={a.undoneAt ? 'text-muted line-through' : undefined}>{t.requests.actionLabel(a.action)}</span>
                  <span className="flex items-center gap-2 text-xs text-muted">
                    {a.undoneAt && <Badge>{t.requests.undoneAt}</Badge>}
                    {formatDateTime(a.createdAt, tz, locale)}
                  </span>
                </li>
              ))}
            </ol>
          )}
        </Card>
      </div>
    </div>
  );
}
