import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { CalendarClock, MapPin } from 'lucide-react';
import { useEffect, useRef, useState } from 'react';
import { useParams } from 'react-router';
import { BodyMarkView } from '@/components/BodyDiagram';
import { Logo } from '@/components/layout/Logo';
import { LanguageToggle } from '@/components/LanguageToggle';
import { MessageThread } from '@/components/MessageThread';
import { AppointmentBadge, QuoteBadge, StageBadge } from '@/components/StatusBadge';
import { Modal } from '@/components/ui/Modal';
import { Badge, Button, ButtonLink, Card, Notice, SectionTitle, Spinner, Textarea } from '@/components/ui/primitives';
import { api } from '@/lib/api/api';
import { isApiError } from '@/lib/api/client';
import type { PortalAppointment, PortalRequest, PortalView } from '@/lib/api/types';
import { formatDateOnly, formatDateTime, formatDuration, formatMoney, tzLabel } from '@/lib/format';
import { errorMessage } from '@/lib/i18n/errors';
import { toLang, useT } from '@/lib/i18n/I18nProvider';
import { showToast } from '@/lib/toast';

export default function PortalPage() {
  const { token = '' } = useParams();
  const { t, setLang } = useT();
  const query = useQuery({ queryKey: ['portal', token], queryFn: () => api.portal(token), enabled: !!token });
  const langApplied = useRef(false);
  const language = query.data?.language;
  useEffect(() => {
    if (language && !langApplied.current) {
      langApplied.current = true;
      setLang(toLang(language), false);
    }
  }, [language, setLang]);

  return (
    <div className="min-h-dvh bg-bg text-fg">
      <header className="mx-auto flex max-w-2xl items-center justify-between px-4 py-2">
        <Logo />
        <LanguageToggle />
      </header>
      <main className="mx-auto max-w-2xl px-4 pt-2 pb-20">
        {query.isPending ? (
          <Spinner />
        ) : query.isError ? (
          <Notice tone="danger">{isApiError(query.error, 'not_found') ? t.portal.invalid : errorMessage(query.error, t)}</Notice>
        ) : (
          <PortalContent token={token} view={query.data} />
        )}
      </main>
    </div>
  );
}

function PortalContent({ token, view }: { token: string; view: PortalView }) {
  const { t } = useT();
  return (
    <div className="flex flex-col gap-8">
      <div>
        <h1 className="font-display text-3xl font-black tracking-tight">{t.portal.hello(view.clientName)}</h1>
        <p className="mt-1 text-muted">{t.portal.with(view.artistName)}</p>
      </div>

      <section>
        <SectionTitle
          actions={
            <ButtonLink to={`/${view.artistSlug}/book`} variant="outline" size="sm">
              {t.portal.bookAgain}
            </ButtonLink>
          }
        >
          {t.portal.appointments}
        </SectionTitle>
        {view.appointments.length === 0 ? (
          <p className="text-sm text-muted">{t.portal.noAppointments}</p>
        ) : (
          <ul className="flex flex-col gap-3">
            {view.appointments.map((a) => (
              <AppointmentItem key={a.id} token={token} appointment={a} />
            ))}
          </ul>
        )}
      </section>

      <section>
        <SectionTitle>{t.portal.requests}</SectionTitle>
        {view.requests.length === 0 ? (
          <p className="text-sm text-muted">{t.portal.noRequests}</p>
        ) : (
          <ul className="flex flex-col gap-4">
            {view.requests.map((r) => (
              <RequestItem key={r.id} token={token} request={r} />
            ))}
          </ul>
        )}
      </section>
    </div>
  );
}

function AppointmentItem({ token, appointment: a }: { token: string; appointment: PortalAppointment }) {
  const { t, locale } = useT();
  const qc = useQueryClient();
  const [open, setOpen] = useState(false);
  const [reason, setReason] = useState('');
  const cancel = useMutation({
    mutationFn: () => api.portalCancel(token, a.id, reason.trim() || undefined),
    onSuccess: () => {
      setOpen(false);
      showToast({ title: t.portal.cancelled, variant: 'success' });
      void qc.invalidateQueries({ queryKey: ['portal', token] });
    },
  });
  return (
    <Card as="li" className="flex flex-col gap-2">
      <div className="flex items-start justify-between gap-3">
        <div>
          <p className="font-semibold">{a.serviceTitle ?? t.portal.appointments}</p>
          <p className="flex items-center gap-1.5 text-sm">
            <CalendarClock className="h-4 w-4 text-muted" aria-hidden />
            {formatDateTime(a.startsAt, a.timeZone, locale)}
          </p>
          <p className="text-xs text-muted">{tzLabel(a.timeZone, locale)}</p>
        </div>
        <AppointmentBadge status={a.status} />
      </div>
      <p className="flex items-start gap-1.5 text-sm text-muted">
        <MapPin className="mt-0.5 h-4 w-4 shrink-0" aria-hidden />
        {[a.locationName, a.locationAddress, a.locationCity].filter(Boolean).join(', ')}
      </p>
      {a.status === 'Pending' && a.holdExpiresAt && (
        <p className="text-sm text-warning">{t.portal.holdUntil(formatDateTime(a.holdExpiresAt, a.timeZone, locale))}</p>
      )}
      {a.canCancel && (
        <Button variant="outline" size="sm" className="self-start" onClick={() => setOpen(true)}>
          {t.portal.cancelAppointment}
        </Button>
      )}
      <Modal
        open={open}
        onOpenChange={setOpen}
        title={t.portal.cancelTitle}
        footer={
          <>
            <Button variant="ghost" onClick={() => setOpen(false)}>
              {t.common.back}
            </Button>
            <Button variant="danger" loading={cancel.isPending} onClick={() => cancel.mutate()}>
              {t.portal.cancelAppointment}
            </Button>
          </>
        }
      >
        <Textarea label={t.portal.cancelReason} value={reason} onChange={(e) => setReason(e.target.value)} maxLength={500} />
        {cancel.error && (
          <Notice tone="danger" className="mt-3">
            {errorMessage(cancel.error, t)}
          </Notice>
        )}
      </Modal>
    </Card>
  );
}

function RequestItem({ token, request: r }: { token: string; request: PortalRequest }) {
  const { t, locale } = useT();
  const qc = useQueryClient();
  const refresh = () => qc.invalidateQueries({ queryKey: ['portal', token] });
  const send = useMutation({ mutationFn: (body: string) => api.portalMessage(token, r.id, body), onSuccess: refresh });
  const decide = useMutation({
    mutationFn: ({ id, accept }: { id: string; accept: boolean }) => api.portalQuote(token, id, accept),
    onSuccess: (_, { accept }) => {
      showToast({ title: accept ? t.portal.accepted : t.portal.rejected, variant: 'success' });
      void refresh();
    },
    onError: () => void refresh(),
  });
  const currency = r.quotes[0]?.currency ?? 'USD';
  const visibleQuotes = r.quotes.filter((q) => q.status !== 'Draft');

  return (
    <Card as="li" className="flex flex-col gap-4">
      <div className="flex items-start justify-between gap-3">
        <p className="text-xs text-muted">{formatDateOnly(r.createdAt.slice(0, 10), locale)}</p>
        {r.projectStatus ? <StageBadge stage={r.projectStatus} /> : <Badge tone="info">{t.status.portalRequest(r.status)}</Badge>}
      </div>
      <p className="whitespace-pre-line">{r.idea}</p>
      <div className="flex items-start gap-4">
        <dl className="grid flex-1 grid-cols-[auto_1fr] gap-x-3 gap-y-1 text-sm">
          <dt className="text-muted">{t.requests.placement}</dt>
          <dd>{r.placement}</dd>
          <dt className="text-muted">{t.requests.size}</dt>
          <dd>{r.size}</dd>
        </dl>
        {r.mark && <BodyMarkView mark={r.mark} />}
      </div>
      {r.imageUrls.length > 0 && (
        <ul className="flex gap-2 overflow-x-auto">
          {r.imageUrls.map((url) => (
            <li key={url} className="h-20 w-20 shrink-0 overflow-hidden rounded-xl bg-surface-2">
              <a href={url} target="_blank" rel="noopener noreferrer">
                <img src={url} alt="" loading="lazy" className="h-full w-full object-cover" />
              </a>
            </li>
          ))}
        </ul>
      )}

      {visibleQuotes.length > 0 && (
        <div>
          <h3 className="mb-2 text-sm font-semibold">{t.portal.quotes}</h3>
          <ul className="flex flex-col gap-2">
            {visibleQuotes.map((q) => (
              <li key={q.id} className="rounded-xl border border-line p-3">
                <div className="flex items-center justify-between gap-2">
                  <span className="text-sm font-semibold">{t.portal.quoteN(q.number)}</span>
                  <QuoteBadge status={q.status} />
                </div>
                <dl className="mt-2 grid grid-cols-[auto_1fr] gap-x-3 gap-y-1 text-sm">
                  <dt className="text-muted">{t.portal.total}</dt>
                  <dd className="font-semibold">{formatMoney(q.totalMinor, q.currency, locale)}</dd>
                  <dt className="text-muted">{t.portal.deposit}</dt>
                  <dd>{formatMoney(q.depositMinor, q.currency, locale)}</dd>
                  {q.estimatedSessions != null && (
                    <>
                      <dt className="text-muted">{t.portal.estimatedSessions}</dt>
                      <dd>{q.estimatedSessions}</dd>
                    </>
                  )}
                </dl>
                {q.notes && <p className="mt-2 text-sm whitespace-pre-line">{q.notes}</p>}
                {q.terms && (
                  <details className="mt-2 text-sm">
                    <summary className="cursor-pointer text-muted">{t.portal.terms}</summary>
                    <p className="mt-1 whitespace-pre-line">{q.terms}</p>
                  </details>
                )}
                {q.status === 'Sent' && (
                  <>
                    {q.expiresAt && <p className="mt-2 text-xs text-muted">{t.portal.validUntil(formatDateOnly(q.expiresAt.slice(0, 10), locale))}</p>}
                    <div className="mt-3 flex gap-2">
                      <Button loading={decide.isPending && decide.variables?.id === q.id && decide.variables.accept} onClick={() => decide.mutate({ id: q.id, accept: true })}>
                        {t.portal.accept}
                      </Button>
                      <Button variant="ghost" disabled={decide.isPending} onClick={() => decide.mutate({ id: q.id, accept: false })}>
                        {t.portal.reject}
                      </Button>
                    </div>
                  </>
                )}
              </li>
            ))}
          </ul>
          {decide.error && (
            <Notice tone="danger" className="mt-2">
              {errorMessage(decide.error, t)}
            </Notice>
          )}
        </div>
      )}

      {r.depositRequiredMinor > 0 && (
        <div className="rounded-xl bg-surface-2 p-3 text-sm">
          <span className="font-semibold">{t.portal.depositStatus}: </span>
          {t.portal.depositReceived(formatMoney(r.depositReceivedMinor, currency, locale), formatMoney(r.depositRequiredMinor, currency, locale))}
        </div>
      )}

      {r.sessions.length > 0 && (
        <div>
          <h3 className="mb-2 text-sm font-semibold">{t.portal.sessions}</h3>
          <ul className="flex flex-col gap-1 text-sm">
            {r.sessions.map((s) => (
              <li key={s.number} className="flex justify-between gap-2">
                <span>
                  {t.portal.sessionN(s.number)} · {formatDuration(s.durationMinutes)}
                </span>
                <span className="text-muted">
                  {s.startsAt && s.timeZone ? formatDateTime(s.startsAt, s.timeZone, locale) : t.portal.toBeScheduled}
                </span>
              </li>
            ))}
          </ul>
        </div>
      )}

      <div>
        <h3 className="mb-2 text-sm font-semibold">{t.portal.messages}</h3>
        <MessageThread
          messages={r.messages}
          self="Client"
          onSend={(body) => send.mutateAsync(body)}
          sending={send.isPending}
          error={send.error ? errorMessage(send.error, t) : null}
          placeholder={t.portal.writeMessage}
          emptyText={t.portal.noMessages}
          labels={{ self: t.portal.you, other: t.portal.artist }}
        />
      </div>
    </Card>
  );
}
